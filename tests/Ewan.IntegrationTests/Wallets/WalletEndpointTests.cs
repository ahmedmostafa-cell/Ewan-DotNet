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

        // A provider's rules are looser and nobody is notified.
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
            (await db.Notifications.CountAsync(n => n.Data.Contains("\"notify_type\":\"withdrawal\""), Ct)).Should().Be(before);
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
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/transactions/" + user, token: noneToken)).Status.Should().Be(HttpStatusCode.Forbidden);
    }
}
