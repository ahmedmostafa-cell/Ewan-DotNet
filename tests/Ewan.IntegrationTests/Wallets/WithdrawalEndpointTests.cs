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

/// <summary>S-050: the dashboard's withdrawal requests — list, show, accept (conditional debit) and reject (reason kept).</summary>
[Trait("Category", "S050")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class WithdrawalEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 990;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A verified client (or a provider with a store) with a wallet holding <paramref name="balance"/>.</summary>
    private async Task<(long Id, string Token)> AccountAsync(bool store, decimal balance)
    {
        var n = Interlocked.Increment(ref _sequence);
        var phone = "515" + n.ToString("D6", CultureInfo.InvariantCulture);
        long country;
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            country = saudi.Id;
            db.Users.Add(new User
            {
                AccountType = store ? AccountTypes.Provider : AccountTypes.Client,
                FullName = "Withdraw " + phone,
                Email = "wd" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Locale = "en",
                Provider = store ? new Provider { StoreName = "Withdraw " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
            });
            await db.SaveChangesAsync(Ct);
        }

        var side = store ? "provider" : "client";
        var (_, body) = await api.PostAsync($"/api/{side}/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = country,
            ["device_token"] = "wd-" + phone,
            ["type"] = "android",
        });
        await using var read = api.CreateContext();
        var id = await read.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);
        await read.Devices.Where(d => d.UserId == id).ExecuteDeleteAsync(Ct);
        await read.Wallets.Where(w => w.UserId == id).ExecuteDeleteAsync(Ct);
        read.Wallets.Add(new Wallet { UserId = id, Balance = balance });
        await read.SaveChangesAsync(Ct);
        return (id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    /// <summary>A pending request made through the S-049 route; its id.</summary>
    private async Task<long> RequestAsync(long user, string token, bool store, object amount)
    {
        var body = new JsonObject
        {
            ["amount"] = JsonValue.Create(amount),
            ["iban"] = "SA0380000000608010167519",
            ["bank_name"] = "Rajhi",
            ["city"] = "Riyadh",
            ["account_number"] = "608010167519",
        };
        if (store)
        {
            body["branch"] = "Olaya";
        }

        var (status, answer) = await api.PostAsync(store ? "/api/provider/withdrawals" : "/api/client/withdrawals", body, token);
        status.Should().Be(HttpStatusCode.OK, answer.ToJsonString());
        await using var db = api.CreateContext();
        return await db.Withdrawals.Where(w => w.UserId == user).OrderByDescending(w => w.Id).Select(w => w.Id).FirstAsync(Ct);
    }

    private async Task<decimal> BalanceAsync(long user)
    {
        await using var db = api.CreateContext();
        return await db.Wallets.Where(w => w.UserId == user).Select(w => w.Balance).SingleAsync(Ct);
    }

    private async Task<Withdrawal> RowAsync(long id)
    {
        await using var db = api.CreateContext();
        return await db.Withdrawals.AsNoTracking().SingleAsync(w => w.Id == id, Ct);
    }

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private static JsonObject Decision(string status, string? reason = null)
    {
        var body = new JsonObject { ["status"] = status };
        if (reason is not null)
        {
            body["rejected_reason"] = reason;
        }

        return body;
    }

    [Fact]
    public async Task The_dashboard_lists_requests_newest_first_by_status_and_shows_one()
    {
        var admin = await AdminAsync();
        var (client, clientToken) = await AccountAsync(false, 100);
        var (store, storeToken) = await AccountAsync(true, 300);
        var fromClient = await RequestAsync(client, clientToken, false, 40.5);
        var fromStore = await RequestAsync(store, storeToken, true, 120);

        // A request without bank details whose requester was deleted prints nulls (no wallet, no user).
        var (gone, _) = await AccountAsync(false, 0);
        long orphan;
        await using (var db = api.CreateContext())
        {
            var row = new Withdrawal { UserId = gone, Amount = 7, Status = "rejected", Note = "", CreatedAt = DateTime.UtcNow.AddDays(-400) };
            db.Withdrawals.Add(row);
            await db.SaveChangesAsync(Ct);
            orphan = row.Id;
            await db.Users.Where(u => u.Id == gone).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTime.UtcNow), Ct);
        }

        // Newest first, 10 a page, Laravel's paginator envelope.
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals", token: admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["status"]!.GetValue<string>().Should().Be("success");
        body["meta"]!["per_page"]!.GetValue<int>().Should().Be(10);
        var all = body["meta"]!["total"]!.GetValue<int>();
        var data = body["data"]!.AsArray();
        data.Count.Should().Be(Math.Min(10, all));
        data[0]!["id"]!.GetValue<long>().Should().Be(fromStore);
        data[1]!["id"]!.GetValue<long>().Should().Be(fromClient);
        var dates = data.Select(d => d!["created_at"]!.GetValue<string>()).ToList();
        dates.Should().BeInDescendingOrder(StringComparer.Ordinal);

        // The status filter; a falsy "0" (or empty) status does not filter, as Laravel's when().
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals?status=pending", token: admin);
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!.AsArray().Select(d => d!["status"]!.GetValue<string>()).Should().OnlyContain(s => s == "pending");
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals?status=0", token: admin)).Body["meta"]!["total"]!.GetValue<int>().Should().Be(all);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals?status=", token: admin)).Body["meta"]!["total"]!.GetValue<int>().Should().Be(all);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals?status=nothing", token: admin)).Body["data"]!.AsArray().Should().BeEmpty();
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals?page=" + (all / 10 + 2), token: admin);
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!.AsArray().Should().BeEmpty();

        // Show: the bank details, the amount, the requester.
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals/" + fromClient, token: admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var shown = body["data"]!;
        shown.AsObject().Select(p => p.Key).Should().Equal(
            "id", "bank_name", "branch", "account_number", "iban", "city", "status", "amount", "currency", "rejected_reason", "client", "created_at");
        shown["bank_name"]!.GetValue<string>().Should().Be("Rajhi");
        shown["branch"].Should().BeNull();
        shown["account_number"]!.GetValue<string>().Should().Be("608010167519");
        shown["iban"]!.GetValue<string>().Should().Be("SA0380000000608010167519");
        shown["city"]!.GetValue<string>().Should().Be("Riyadh");
        shown["status"]!.GetValue<string>().Should().Be("pending");
        shown["amount"]!.GetValue<double>().Should().Be(40.5);
        shown["rejected_reason"].Should().BeNull();
        shown["client"]!["id"]!.GetValue<long>().Should().Be(client);
        shown["client"]!["user_type"]!.GetValue<string>().Should().Be("client");
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals/" + fromStore, token: admin)).Body["data"]!["branch"]!.GetValue<string>().Should().Be("Olaya");

        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals/" + orphan, token: admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["client"].Should().BeNull();
        body["data"]!["bank_name"].Should().BeNull();
        body["data"]!["iban"].Should().BeNull();
        body["data"]!["rejected_reason"].Should().BeNull();

        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals/abc", token: admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals/99999999", token: admin)).Status.Should().Be(HttpStatusCode.NotFound);

        // Staff only; the resource routes Laravel never implemented answer 500 (decision 2).
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals", token: clientToken)).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
        (await api.PostAsync("/api/dashboard/withdrawals", new JsonObject(), admin)).Status.Should().Be(HttpStatusCode.InternalServerError);
        (await api.SendAsync(HttpMethod.Put, "/api/dashboard/withdrawals/" + fromClient, token: admin)).Status.Should().Be(HttpStatusCode.InternalServerError);
        (await api.SendAsync(HttpMethod.Patch, "/api/dashboard/withdrawals/" + fromClient, token: admin)).Status.Should().Be(HttpStatusCode.InternalServerError);
        (await api.SendAsync(HttpMethod.Delete, "/api/dashboard/withdrawals/" + fromClient, token: admin)).Status.Should().Be(HttpStatusCode.InternalServerError);
        (await RowAsync(fromClient)).Status.Should().Be("pending");
    }

    [Fact]
    public async Task Acceptance_debits_once_within_the_balance_and_rejection_keeps_the_reason()
    {
        var admin = await AdminAsync();

        // Validation comes before the lookup.
        var (status, body) = await api.PostAsync("/api/dashboard/change_status/abc", new JsonObject(), admin);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("status");
        (status, body) = await api.PostAsync("/api/dashboard/change_status/abc", Decision("rejected"), admin);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("rejected_reason");
        (status, body) = await api.PostAsync("/api/dashboard/change_status/abc", Decision("rejected", "ab"), admin);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("rejected_reason");
        (await api.PostAsync("/api/dashboard/change_status/abc", Decision("accepted"), admin)).Status.Should().Be(HttpStatusCode.NotFound);

        // Rejected: the reason is kept and printed; the balance does not move; a second decision is 404.
        var (client, token) = await AccountAsync(false, 100);
        var rejected = await RequestAsync(client, token, false, 30);
        (status, body) = await api.PostAsync("/api/dashboard/change_status/" + rejected, Decision("rejected", "IBAN does not match"), admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("Your withdrawal request rejected");
        var row = await RowAsync(rejected);
        row.Status.Should().Be("rejected");
        row.ReviewedByUserId.Should().NotBeNull();
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/withdrawals/" + rejected, token: admin)).Body["data"]!["rejected_reason"]!.GetValue<string>()
            .Should().Be("IBAN does not match");
        (await BalanceAsync(client)).Should().Be(100);
        (await api.PostAsync("/api/dashboard/change_status/" + rejected, Decision("accepted"), admin)).Status.Should().Be(HttpStatusCode.NotFound);

        // The balance fell below the amount since the request: refused, still pending.
        var shortOf = await RequestAsync(client, token, false, 60);
        (await api.PostAsync("/api/dashboard/charge/" + client, new JsonObject { ["type"] = "withdrawal", ["amount"] = 50 }, admin)).Status.Should().Be(HttpStatusCode.OK);
        (status, body) = await api.PostAsync("/api/dashboard/change_status/" + shortOf, Decision("accepted"), admin);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["message"]!.GetValue<string>().Should().Be("User balance is not enough");
        (await RowAsync(shortOf)).Status.Should().Be("pending");
        (await BalanceAsync(client)).Should().Be(50);

        // The requester was deleted since (optional($withdrawal->user)->wallet fails): Laravel's catch, with the key "messages"; nothing changes.
        await using (var db = api.CreateContext())
        {
            await db.Users.Where(u => u.Id == client).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTime.UtcNow), Ct);
        }

        (status, body) = await api.PostAsync("/api/dashboard/change_status/" + shortOf, Decision("accepted"), admin, "ar");
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.AsObject().Select(p => p.Key).Should().Equal("status", "data", "messages");
        (await RowAsync(shortOf)).Status.Should().Be("pending");

        // Accepted (a provider's deposit wallet, decision 7): debited once, recorded with the bank details; concurrent decisions apply once.
        var (store, storeToken) = await AccountAsync(true, 200);
        var accepted = await RequestAsync(store, storeToken, true, 150);
        var both = await Task.WhenAll(
            api.PostAsync("/api/dashboard/change_status/" + accepted, Decision("accepted"), admin),
            api.PostAsync("/api/dashboard/change_status/" + accepted, Decision("accepted"), admin));
        both.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.NotFound]);
        both.Single(r => r.Status == HttpStatusCode.OK).Body["message"]!.GetValue<string>().Should().Be("Your withdrawal request accepted");
        (await BalanceAsync(store)).Should().Be(50);
        row = await RowAsync(accepted);
        row.Status.Should().Be("accepted");
        row.ReviewedByUserId.Should().NotBeNull();
        await using (var db = api.CreateContext())
        {
            var movement = await db.WalletTransactions.SingleAsync(t => t.UserId == store && t.Type == "withdrawal", Ct);
            movement.Amount.Should().Be(150);
            movement.BalanceBefore.Should().Be(200);
            movement.BalanceAfter.Should().Be(50);
            movement.AddedByUserId.Should().Be(row.ReviewedByUserId);
            movement.BankData.Should().Be("{\"bank_name\":\"Rajhi\",\"branch\":\"Olaya\",\"account_number\":\"608010167519\",\"iban\":\"SA0380000000608010167519\"}");
        }

        // Staff only.
        (await api.PostAsync("/api/dashboard/change_status/" + shortOf, Decision("accepted"), storeToken)).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }
}
