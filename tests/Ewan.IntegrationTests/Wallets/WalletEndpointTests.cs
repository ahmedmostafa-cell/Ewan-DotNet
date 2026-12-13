using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Wallets;

/// <summary>S-049: wallet history, card top-ups (one credit per gateway transaction), withdrawal requests, staff adjustments.</summary>
[Trait("Category", "S049")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class WalletEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 990;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A verified account (with a store when <paramref name="store"/>), without a wallet unless <paramref name="balance"/> is given.</summary>
    private async Task<(long Id, string Token)> AccountAsync(bool store, decimal? balance = null)
    {
        var n = Interlocked.Increment(ref _sequence);
        var phone = "518" + n.ToString("D6", CultureInfo.InvariantCulture);
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            var user = new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Wallet " + phone,
                Email = "wl" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Locale = "en",
                Provider = store ? new Provider { StoreName = "Wallet " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            if (balance is { } amount)
            {
                db.Wallets.Add(new Wallet { UserId = user.Id, Balance = amount });
                await db.SaveChangesAsync(Ct);
            }
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "wl-" + phone,
            ["type"] = "android",
        });
        await using var read = api.CreateContext();
        var id = await read.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);
        await read.Devices.Where(d => d.UserId == id).ExecuteDeleteAsync(Ct);

        // A login may open a wallet; the test decides whether one exists.
        if (balance is null)
        {
            await read.Wallets.Where(w => w.UserId == id).ExecuteDeleteAsync(Ct);
        }

        return (id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<decimal> BalanceAsync(long user)
    {
        await using var db = api.CreateContext();
        return await db.Wallets.Where(w => w.UserId == user).Select(w => w.Balance).SingleAsync(Ct);
    }

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private static JsonObject Charge(string reference, object amount) => new() { ["transaction_id"] = reference, ["amount"] = JsonValue.Create(amount) };

    private static JsonObject Bank(object? amount, string iban = "SA0380000000608010167519", string account = "608010167519")
    {
        var body = new JsonObject { ["iban"] = iban, ["bank_name"] = "Rajhi", ["city"] = "Riyadh", ["account_number"] = account };
        if (amount is not null)
        {
            body["amount"] = JsonValue.Create(amount);
        }

        return body;
    }

    [Fact]
    public async Task A_top_up_credits_once_per_gateway_transaction_and_is_recorded_for_review()
    {
        var (user, token) = await AccountAsync(false);
        var tag = user.ToString(CultureInfo.InvariantCulture);

        // No wallet yet: balance 0; the first top-up opens it.
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/wallet_transations", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["balance"]!.GetValue<double>().Should().Be(0);
        body["data"]!.AsArray().Should().BeEmpty();
        (status, body) = await api.PostAsync("/api/client/charge", Charge("chg-" + tag + "-a", 100.5), token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("Charge wallet successfully");
        body["data"]!["balance_before"]!.GetValue<double>().Should().Be(0);
        body["data"]!["balance_after"]!.GetValue<double>().Should().Be(100.5);
        body["data"]!["type"]!.GetValue<string>().Should().Be("charge");
        body["data"]!["object"]!["key_data"]!["id"]!.GetValue<long>().Should().Be(user);
        body["data"]!["create_time"]!.GetValue<string>().Should().MatchRegex("^[0-9]{2}:[0-9]{2} (am|pm)$");
        await using (var db = api.CreateContext())
        {
            var payment = await db.Payments.SingleAsync(p => p.GatewayReference == "chg-" + tag + "-a", Ct);
            payment.Purpose.Should().Be("wallet_topup");
            payment.NeedsReview.Should().BeTrue();
            payment.Amount.Should().Be(100.5m);
            (await db.WalletTransactions.SingleAsync(t => t.UserId == user, Ct)).PaymentId.Should().Be(payment.Id);
        }

        // Decision 1: the same gateway transaction never credits again (Laravel credited it on every call).
        (status, body) = await api.PostAsync("/api/client/charge", Charge("chg-" + tag + "-a", 100.5), token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity, body.ToJsonString());
        body["status"]!.GetValue<string>().Should().Be("fail");
        (await BalanceAsync(user)).Should().Be(100.5m);

        // A failure after the payment row (here a failing ledger insert, as a concurrent winner would) leaves nothing behind.
        var trigger = "wl_race_" + tag;
        await api.SqlAsync($"CREATE TRIGGER {trigger} BEFORE INSERT ON wallet_transactions FOR EACH ROW BEGIN IF NEW.transaction_id = 'chg-{tag}-boom' THEN " +
            "SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'race'; END IF; END");
        try
        {
            (status, _) = await api.PostAsync("/api/client/charge", Charge("chg-" + tag + "-boom", 7), token);
            status.Should().Be(HttpStatusCode.UnprocessableEntity);
        }
        finally
        {
            await api.SqlAsync($"DROP TRIGGER {trigger}");
        }

        (await BalanceAsync(user)).Should().Be(100.5m);
        await using (var db = api.CreateContext())
        {
            (await db.Payments.AnyAsync(p => p.GatewayReference == "chg-" + tag + "-boom", Ct)).Should().BeFalse();
        }

        // max_charge bounds the amount.
        await api.SettingAsync("max_charge", "50");
        try
        {
            (status, body) = await api.PostAsync("/api/client/charge", Charge("chg-" + tag + "-max", 60), token);
            status.Should().Be(HttpStatusCode.UnprocessableEntity);
            body["errors"]!["amount"]![0]!.GetValue<string>().Should().Be("Maximun charge value is 50");

            // The client's request words the bounds itself; the provider's uses Laravel's default messages.
            (status, body) = await api.PostAsync("/api/client/charge", Charge("chg-" + tag + "-min", 0), token);
            body["errors"]!["amount"]![0]!.GetValue<string>().Should().Be("Minimum charge value is 1");
            (status, body) = await api.PostAsync("/api/provider/charge", Charge("chg-" + tag + "-pmax", 60), token);
            status.Should().Be(HttpStatusCode.UnprocessableEntity);
            body["errors"]!["amount"]![0]!.GetValue<string>().Should().NotBe("Maximun charge value is 50");
        }
        finally
        {
            await api.SettingAsync("max_charge", null);
        }

        // The latest four with the balance; all of them newest first.
        foreach (var k in new[] { "b", "c", "d", "e" })
        {
            (await api.PostAsync("/api/provider/charge", Charge("chg-" + tag + "-" + k, 1), token)).Status.Should().Be(HttpStatusCode.OK);
        }

        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/wallet_transations", token: token, locale: "ar");
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!.AsArray().Should().HaveCount(4);
        body["balance"]!.GetValue<double>().Should().Be(104.5);
        body["currency"]!.GetValue<string>().Should().Be("ر.س");
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/all_transations", token: token);
        status.Should().Be(HttpStatusCode.OK);
        var amounts = body["data"]!.AsArray().Select(t => t!["amount"]!.GetValue<double>()).ToList();
        amounts.Should().Equal(1, 1, 1, 1, 100.5);
    }

    [Fact]
    public async Task Withdrawal_requests_need_the_balance_and_one_pending_request_and_hold_nothing()
    {
        var (_, poorToken) = await AccountAsync(false);
        var (status, body) = await api.PostAsync("/api/client/withdrawals", Bank(10), poorToken);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["message"]!.GetValue<string>().Should().Be("There is not enough balance to withdraw");
        (status, body) = await api.PostAsync("/api/client/withdrawals", Bank("abc"), poorToken);
        body["message"]!.GetValue<string>().Should().Be("There is not enough balance to withdraw");

        // Without an amount the request reaches validation.
        (status, body) = await api.PostAsync("/api/client/withdrawals", Bank(null), poorToken);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!["amount"].Should().NotBeNull();

        var (client, token) = await AccountAsync(false, 80);
        (status, body) = await api.PostAsync("/api/client/withdrawals", Bank(50, "sa12", "12"), token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Contain(["iban", "account_number"]);
        var since = DateTime.UtcNow.AddSeconds(-2);
        (status, body) = await api.PostAsync("/api/client/withdrawals", Bank(50), token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("Wait for the withdrawal confirmation");
        await using (var db = api.CreateContext())
        {
            var request = await db.Withdrawals.SingleAsync(w => w.UserId == client, Ct);
            request.Status.Should().Be("pending");
            request.Amount.Should().Be(50);
            request.BankData.Should().Contain("\"iban\":\"SA0380000000608010167519\"").And.Contain("\"branch\":null");
            var staff = await db.Users.Where(u => u.AccountType == AccountTypes.Staff).Select(u => u.Id).ToListAsync(Ct);
            var sent = await db.Notifications.Where(n => n.Type == @"App\Notifications\ManagementNotification" && n.CreatedAt >= since && n.Data.Contains("\"notify_type\":\"withdrawal\""))
                .ToListAsync(Ct);
            sent.Select(n => n.UserId).Should().BeEquivalentTo(staff);
            sent[0].Data.Should().Contain("\"notify_id\":" + request.Id.ToString(CultureInfo.InvariantCulture));
        }

        // The request holds nothing: the balance moves only when the dashboard accepts it (S-050).
        (await BalanceAsync(client)).Should().Be(80);
        (status, body) = await api.PostAsync("/api/client/withdrawals", Bank(5), token, "ar");
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["message"]!.GetValue<string>().Trim().Should().StartWith("لديك طلب سحب آخر");

        // A provider's rules are looser; F-05 decision 8 (F228): its request notifies every staff account too.
        var (store, storeToken) = await AccountAsync(true, 200);
        int before;
        await using (var db = api.CreateContext())
        {
            before = await db.Notifications.CountAsync(n => n.Data.Contains("\"notify_type\":\"withdrawal\""), Ct);
        }

        (status, body) = await api.PostAsync("/api/provider/withdrawals", Bank(150, "x", "1"), storeToken);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        await using (var db = api.CreateContext())
        {
            (await db.Withdrawals.CountAsync(w => w.UserId == store, Ct)).Should().Be(1);
            var staff = await db.Users.CountAsync(u => u.AccountType == AccountTypes.Staff, Ct);
            (await db.Notifications.CountAsync(n => n.Data.Contains("\"notify_type\":\"withdrawal\""), Ct)).Should().Be(before + staff);
        }
    }

    [Fact]
    public async Task The_dashboard_shows_a_wallet_and_adjusts_it_without_overdrawing()
    {
        var admin = await AdminAsync();
        var (none, noneToken) = await AccountAsync(false);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/transactions/" + none, token: admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/transactions/abc", token: admin)).Status.Should().Be(HttpStatusCode.NotFound);

        var (user, _) = await AccountAsync(false, 40);

        // Validation comes before the lookup; then a missing user is 404.
        var (status, body) = await api.PostAsync("/api/dashboard/charge/abc", new JsonObject { ["type"] = "gift" }, admin);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("type", "amount");
        (await api.PostAsync("/api/dashboard/charge/" + none, new JsonObject { ["type"] = "charge", ["amount"] = 5 }, admin)).Status.Should().Be(HttpStatusCode.NotFound);

        // A debit past the balance is refused; a debit and a credit are recorded with the staff member.
        (status, body) = await api.PostAsync("/api/dashboard/charge/" + user, new JsonObject { ["type"] = "withdrawal", ["amount"] = 41 }, admin);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["message"]!.GetValue<string>().Should().Be("User balance is not enough");
        (status, body) = await api.PostAsync("/api/dashboard/charge/" + user, new JsonObject { ["type"] = "withdrawal", ["amount"] = 10.5 }, admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("withdrawal successfully");
        (status, body) = await api.PostAsync("/api/dashboard/charge/" + user, new JsonObject { ["type"] = "charge", ["amount"] = 5 }, admin, "ar");
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("تم الايداع بنجاح");
        (await BalanceAsync(user)).Should().Be(34.5m);

        // Decision 4: two debits that each fit but together overdraw — only one applies.
        var both = await Task.WhenAll(
            api.PostAsync("/api/dashboard/charge/" + user, new JsonObject { ["type"] = "withdrawal", ["amount"] = 30 }, admin),
            api.PostAsync("/api/dashboard/charge/" + user, new JsonObject { ["type"] = "withdrawal", ["amount"] = 30 }, admin));
        both.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1);
        (await BalanceAsync(user)).Should().Be(4.5m);

        // The wallet: balance and the movements newest first, 15 a page.
        await using (var db = api.CreateContext())
        {
            var wallet = await db.Wallets.SingleAsync(w => w.UserId == user, Ct);
            for (var i = 0; i < 14; i++)
            {
                db.WalletTransactions.Add(new WalletTransaction
                {
                    UserId = user,
                    WalletId = wallet.Id,
                    Type = "charge",
                    Amount = 1,
                    BalanceBefore = 0,
                    BalanceAfter = 1,
                    CreatedAt = DateTime.UtcNow.AddDays(-1),
                });
            }

            await db.SaveChangesAsync(Ct);
        }

        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/transactions/" + user, token: admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["balance"]!.GetValue<double>().Should().Be(4.5);
        var first = body["data"]!["transactions"]!.AsArray();
        first.Should().HaveCount(15);
        first[0]!["type"]!.GetValue<string>().Should().Be("withdrawal");
        first[0]!["amount"]!.GetValue<double>().Should().Be(30);
        first[0]!["bank_data"]!.GetValue<string>().Should().Be("[]");
        first[0]!["order"].Should().BeNull();
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/transactions/" + user + "?page=2", token: admin);
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!["transactions"]!.AsArray().Should().HaveCount(2);
        await using (var db = api.CreateContext())
        {
            (await db.WalletTransactions.Where(t => t.UserId == user && t.AddedByUserId != null).CountAsync(Ct)).Should().Be(3);
        }

        // Staff only.
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/transactions/" + user, token: noneToken)).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    /// <summary>The payments recorded for a gateway id (Q-04).</summary>
    private async Task<List<Payment>> PaymentsAsync(string reference)
    {
        await using var db = api.CreateContext();
        return await db.Payments.Where(p => p.GatewayReference == reference).ToListAsync(Ct);
    }

    [Fact]
    [Trait("Category", "Q04")]
    public async Task With_the_tap_key_set_a_top_up_credits_only_a_captured_charge_of_that_amount()
    {
        var (user, token) = await AccountAsync(false, balance: 10);
        var tag = "q04w" + user.ToString(CultureInfo.InvariantCulture);
        var tap = new FakeTap();
        var verified = api.Factory.WithTap(tap);

        // F114 / E1: what the release app sends today (the SDK's source id) is no Tap charge: refused, nothing kept, nothing credited.
        var (status, body) = await verified.PostAsync("/api/client/charge", Charge("tok_" + tag, 100), token);
        (status, body["status"]!.GetValue<string>(), body["data"], body["message"]!.GetValue<string>())
            .Should().Be((HttpStatusCode.UnprocessableEntity, "fail", (JsonNode?)null, "The data was not saved, please try again"), "the existing failure answer");
        (await PaymentsAsync("tok_" + tag)).Should().BeEmpty();

        // Not captured (declined): refused, nothing kept.
        tap.Charge("chg_declined_" + tag, "DECLINED", 100);
        (await verified.PostAsync("/api/client/charge", Charge("chg_declined_" + tag, 100), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await PaymentsAsync("chg_declined_" + tag)).Should().BeEmpty();

        // Captured for 1 while 100 is claimed: refused; the 1 Tap took is kept uncredited and flagged for the accountant.
        tap.Charge("chg_small_" + tag, "CAPTURED", 1);
        (await verified.PostAsync("/api/client/charge", Charge("chg_small_" + tag, 100), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        var kept = (await PaymentsAsync("chg_small_" + tag)).Should().ContainSingle().Subject;
        (kept.Purpose, kept.Scope, kept.Amount, kept.NeedsReview, kept.Currency).Should().Be(("wallet_topup", "unallocated", 1m, true, "SAR"));
        kept.GatewayResponse.Should().Be("""{"id":"chg_small_TAG","status":"CAPTURED","amount":1,"currency":"SAR"}""".Replace("TAG", tag, StringComparison.Ordinal),
            "only the checked fields are kept, never card or customer data");

        // Captured in another currency: refused and kept.
        tap.Charge("chg_kwd_" + tag, "CAPTURED", 100, "KWD");
        (await verified.PostAsync("/api/client/charge", Charge("chg_kwd_" + tag, 100), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await PaymentsAsync("chg_kwd_" + tag)).Single().Currency.Should().Be("KWD");
        (await BalanceAsync(user)).Should().Be(10m);

        // The legitimate top-up: captured, same amount and currency → credited, verified (no review flag).
        tap.Charge("chg_ok_" + tag, "CAPTURED", 100.5m);
        (status, body) = await verified.PostAsync("/api/client/charge", Charge("chg_ok_" + tag, 100.5), token);
        (status, body["message"]!.GetValue<string>(), body["data"]!["balance_after"]!.GetValue<double>()).Should().Be((HttpStatusCode.OK, "Charge wallet successfully", 110.5));
        var paid = (await PaymentsAsync("chg_ok_" + tag)).Single();
        (paid.Scope, paid.NeedsReview, paid.Amount).Should().Be(((string?)null, false, 100.5m));

        // The id already used: refused without asking Tap again.
        var asked = tap.Requests.Count;
        (await verified.PostAsync("/api/client/charge", Charge("chg_ok_" + tag, 100.5), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (tap.Requests.Count, await BalanceAsync(user)).Should().Be((asked, 110.5m));
        tap.Requests.Should().OnlyContain(r => r.Auth == "Bearer " + TapTestHost.Key && r.Url.StartsWith("https://api.tap.company/v2/charges/", StringComparison.Ordinal));

        // The provider's top-up is verified the same way.
        tap.Charge("chg_p_" + tag, "CAPTURED", 5);
        (await verified.PostAsync("/api/provider/charge", Charge("chg_p_" + tag, 5), token)).Status.Should().Be(HttpStatusCode.OK);
        (await BalanceAsync(user)).Should().Be(115.5m);

        // Without the key (the default host): today's behaviour, trusted and flagged.
        (await api.PostAsync("/api/client/charge", Charge("tok_" + tag, 4.5), token)).Status.Should().Be(HttpStatusCode.OK);
        ((await PaymentsAsync("tok_" + tag)).Single().NeedsReview, await BalanceAsync(user)).Should().Be((true, 120m));
    }

    [Fact]
    [Trait("Category", "Q04")]
    public async Task Top_up_limits_are_checked_before_the_card_is_charged_and_money_taken_past_them_is_kept()
    {
        var (user, token) = await AccountAsync(false, balance: 0);
        var tag = "q04l" + user.ToString(CultureInfo.InvariantCulture);
        await api.SettingAsync("max_charge", "500");
        try
        {
            // F129: the check the app calls before opening Tap's sheet answers the limits, or charge's own 422.
            var (status, body) = await api.PostAsync("/api/client/charge/check", new JsonObject { ["amount"] = 100 }, token);
            (status, body["status"]!.GetValue<string>(), body["message"]!.GetValue<string>(), body["data"]!["min_charge"]!.GetValue<double>(),
                    body["data"]!["max_charge"]!.GetValue<double>())
                .Should().Be((HttpStatusCode.OK, "success", "", 1d, 500d));
            (status, body) = await api.PostAsync("/api/client/charge/check", new JsonObject { ["amount"] = 600 }, token);
            (status, body["errors"]!["amount"]![0]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "Maximun charge value is 500"));
            (status, body) = await api.PostAsync("/api/client/charge/check", new JsonObject { ["amount"] = 0 }, token);
            body["errors"]!["amount"]![0]!.GetValue<string>().Should().Be("Minimum charge value is 1");
            (status, body) = await api.PostAsync("/api/client/charge/check", new JsonObject(), token);
            status.Should().Be(HttpStatusCode.UnprocessableEntity);
            body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(["amount"], "no transaction id is asked yet");
            (status, body) = await api.PostAsync("/api/provider/charge/check", new JsonObject { ["amount"] = 600 }, token);
            status.Should().Be(HttpStatusCode.UnprocessableEntity);
            body["errors"]!["amount"]![0]!.GetValue<string>().Should().Contain("500").And.NotBe("Maximun charge value is 500", "the provider's request uses the default message");
            (await api.PostAsync("/api/provider/charge/check", new JsonObject { ["amount"] = "500" }, token)).Status.Should().Be(HttpStatusCode.OK);
            (await api.SendAsync(HttpMethod.Post, "/api/client/charge/check", new JsonObject { ["amount"] = 1 })).Status.Should().Be(HttpStatusCode.Unauthorized);

            // Charged anyway (an older app): the same 422 as before, but the money is kept uncredited and flagged, not dropped.
            (status, body) = await api.PostAsync("/api/client/charge", Charge("tok_over_" + tag, 600), token);
            (status, body["errors"]!["amount"]![0]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "Maximun charge value is 500"));
            var kept = (await PaymentsAsync("tok_over_" + tag)).Should().ContainSingle().Subject;
            (kept.Purpose, kept.Scope, kept.Amount, kept.NeedsReview).Should().Be(("wallet_topup", "unallocated", 600m, true));
            (await BalanceAsync(user)).Should().Be(0m);

            // Posted again: still refused, kept once.
            (await api.PostAsync("/api/client/charge", Charge("tok_over_" + tag, 600), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await PaymentsAsync("tok_over_" + tag)).Should().ContainSingle();

            // A request that is invalid anyway (no id, a non-numeric amount) keeps nothing.
            (await api.PostAsync("/api/client/charge", new JsonObject { ["amount"] = 600 }, token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await api.PostAsync("/api/client/charge", Charge("tok_text_" + tag, "lots"), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await PaymentsAsync("tok_text_" + tag)).Should().BeEmpty();

            // With the Tap key: a captured charge past the limit is kept at Tap's amount; an unknown id keeps nothing.
            var tap = new FakeTap();
            var verified = api.Factory.WithTap(tap);
            tap.Charge("chg_over_" + tag, "CAPTURED", 750);
            (await verified.PostAsync("/api/client/charge", Charge("chg_over_" + tag, 750), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await PaymentsAsync("chg_over_" + tag)).Single().Should().Match<Payment>(p => p.Amount == 750m && p.NeedsReview && p.Scope == "unallocated" && p.GatewayResponse != null);
            (await verified.PostAsync("/api/client/charge", Charge("tok_under_" + tag, 0), token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await PaymentsAsync("tok_under_" + tag)).Should().BeEmpty();

            // Within the limits nothing changes: credited.
            (await api.PostAsync("/api/client/charge", Charge("tok_in_" + tag, 500), token)).Status.Should().Be(HttpStatusCode.OK);
            (await BalanceAsync(user)).Should().Be(500m);
        }
        finally
        {
            await api.SettingAsync("max_charge", null);
        }
    }

    /// <summary>
    /// G-05 decision 1 (D14): the provider's wallet lists page when <c>page</c> is sent (15 a page, Laravel's <c>links</c> and
    /// <c>meta</c>, <c>balance</c> and <c>currency</c> kept); without it, and on the client routes, they answer as before.
    /// </summary>
    [Fact]
    [Trait("Category", "G05")]
    public async Task G05_D14_provider_wallet_lists_page_when_asked_and_the_client_routes_never_do()
    {
        var (user, token) = await AccountAsync(true, 170);
        List<long> newest;
        await using (var db = api.CreateContext())
        {
            var wallet = await db.Wallets.SingleAsync(w => w.UserId == user, Ct);
            for (var i = 1; i <= 17; i++)
            {
                db.WalletTransactions.Add(new WalletTransaction
                {
                    UserId = user,
                    WalletId = wallet.Id,
                    Type = "charge",
                    Amount = 10,
                    BalanceBefore = (i - 1) * 10,
                    BalanceAfter = i * 10,
                    CreatedAt = DateTime.UtcNow,
                });
            }

            await db.SaveChangesAsync(Ct);
            newest = await db.WalletTransactions.Where(t => t.UserId == user).OrderByDescending(t => t.Id).Select(t => t.Id).ToListAsync(Ct);
        }

        async Task<JsonNode> Get(string path)
        {
            var (status, body) = await api.SendAsync(HttpMethod.Get, path, token: token);
            status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
            return body;
        }

        static string[] Keys(JsonNode body) => body.AsObject().Select(p => p.Key).ToArray();
        static long[] Ids(JsonNode body) => body["data"]!.AsArray().Select(t => t!["id"]!.GetValue<long>()).ToArray();

        // Without page: unchanged (the latest four with the balance; every movement).
        var latest = await Get("/api/provider/wallet_transations");
        Keys(latest).Should().Equal("status", "message", "data", "balance", "currency");
        Ids(latest).Should().Equal(newest.Take(4));
        Ids(await Get("/api/provider/all_transations")).Should().Equal(newest);

        // With page: 15 a page of every movement, newest first.
        var first = await Get("/api/provider/wallet_transations?page=1");
        Keys(first).Should().Equal("data", "links", "meta", "status", "message", "balance", "currency");
        Ids(first).Should().Equal(newest.Take(15));
        (first["meta"]!["total"]!.GetValue<long>(), first["meta"]!["last_page"]!.GetValue<long>(), first["meta"]!["per_page"]!.GetValue<long>(),
            first["balance"]!.GetValue<double>(), first["currency"]!.GetValue<string>(), first["status"]!.GetValue<string>())
            .Should().Be((17L, 2L, 15L, 170d, latest["currency"]!.GetValue<string>(), "success"));
        first["links"]!["next"]!.GetValue<string>().Should().EndWith("/api/provider/wallet_transations?page=2");
        var second = await Get("/api/provider/all_transations?page=2");
        Keys(second).Should().Equal("data", "links", "meta", "status", "message");
        Ids(second).Should().Equal(newest.Skip(15));
        second["meta"]!["current_page"]!.GetValue<long>().Should().Be(2);
        Ids(await Get("/api/provider/all_transations?page=x")).Should().Equal(newest.Take(15), "an unreadable page is page 1, as Laravel's paginator");

        // The client routes (the mobile app) never page.
        var client = await Get("/api/client/wallet_transations?page=1");
        Keys(client).Should().Equal(Keys(latest));
        Ids(client).Should().Equal(newest.Take(4));
        var clientAll = await Get("/api/client/all_transations?page=2");
        Keys(clientAll).Should().Equal("status", "message", "data");
        Ids(clientAll).Should().Equal(newest);
    }
}
