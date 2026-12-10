using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Accounting;

/// <summary>F-04: the accountant's per-vendor statement, payouts, and the lookups every staff member may read.</summary>
[Trait("Category", "F04")]
[Collection(Infrastructure.SeededDatabaseGroup.Name)]
public sealed class VendorStatementTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static readonly DateTime InMarch = new(2020, 3, 10, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime InJanuary = new(2020, 1, 10, 9, 0, 0, DateTimeKind.Utc);
    private const string March = "from=2020-03-01&to=2020-03-31";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_list_gives_each_vendor_the_period_figures_and_the_all_time_balance()
    {
        var vendor = await VendorAsync(withHistory: true);
        var idle = await VendorAsync(withHistory: false);
        var token = await AccountantAsync();

        var march = await RowAsync(token, $"keyword={vendor.Store}&{March}");
        Figures(march).Should().Equal(1, 200, 1, 100, -8, -20, 90, 30, 92);
        var all = await RowAsync(token, $"keyword={vendor.Store}");
        Figures(all).Should().Equal(2, 260, 2, 150, -8, -20, 90, 30, 92);
        var january = await RowAsync(token, $"keyword={vendor.Store}&to=2020-02-01");
        Figures(january).Should().Equal(1, 60, 1, 50, 0, 0, 0, 0, 92);
        (march["name"]!.GetValue<string>(), march["store_name"]!.GetValue<string>()).Should().Be((vendor.Name, vendor.Store));

        var idleRow = await RowAsync(token, $"keyword={idle.Store}");
        Figures(idleRow).Should().Equal(0, 0, 0, 0, 0, 0, 0, 0, 0);
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/accounting/vendors?keyword={idle.Store}&has_balance=1", token)).Body["data"]!.AsArray()
            .Should().BeEmpty("has_balance keeps vendors owed money");
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/accounting/vendors?keyword={vendor.Store}&has_balance=1", token)).Body["data"]!.AsArray()
            .Should().ContainSingle();

        var bad = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/accounting/vendors?from=yesterday-ish", token);
        bad.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        bad.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("from");
    }

    [Fact]
    public async Task The_statement_lists_the_period_ledger_newest_first_with_payout_details()
    {
        var vendor = await VendorAsync(withHistory: true);
        var token = await AccountantAsync();
        var shown = await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/accounting/vendors/{vendor.Id}?{March}", token);
        shown.Status.Should().Be(HttpStatusCode.OK);
        Figures(shown.Body["data"]!).Should().Equal(1, 200, 1, 100, -8, -20, 90, 30, 92);
        var entries = shown.Body["entries"]!["data"]!.AsArray();
        entries.Select(e => e!["type"]!.GetValue<string>()).Should().Equal("payout", "commission_reversal", "sale_reversal", "commission", "sale");
        entries[0]!["payout"]!["reference"]!.GetValue<string>().Should().Be("TRX-1");
        entries[0]!["type_trans"]!.GetValue<string>().Should().Be("Payout");
        entries[4]!["payout"].Should().BeNull();
        entries[4]!["order_id"]!.GetValue<long>().Should().BePositive();
        shown.Body["entries"]!["meta"]!["total"]!.GetValue<long>().Should().Be(5);

        var client = await api.TokenForAsync(u => u.AccountType == AccountTypes.Client);
        await using (var db = api.CreateContext())
        {
            var clientId = await db.Users.Where(u => u.AccountType == AccountTypes.Client).Select(u => u.Id).FirstAsync(Ct);
            (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/accounting/vendors/{clientId}", token)).Status.Should().Be(HttpStatusCode.NotFound, "not a vendor");
        }

        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/accounting/vendors/99999999", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/accounting/vendors", client)).Status.Should().Be(HttpStatusCode.Unauthorized, "not staff (FE-37)");
    }

    [Fact]
    public async Task A_payout_is_validated_against_the_balance_and_posts_one_ledger_entry()
    {
        var vendor = await VendorAsync(withHistory: true);
        var token = await AccountantAsync();
        var path = $"/api/dashboard/accounting/vendors/{vendor.Id}/payouts";
        foreach (var (body, field) in new (JsonObject, string)[]
        {
            (new() { ["amount"] = "92.01", ["method"] = "cash" }, "amount"),
            (new() { ["amount"] = "0", ["method"] = "cash" }, "amount"),
            (new() { ["amount"] = "1.005", ["method"] = "cash" }, "amount"),
            (new() { ["amount"] = "10", ["method"] = "cheque" }, "method"),
        })
        {
            var refused = await api.SendJsonAsync(HttpMethod.Post, path, token, body);
            refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity, body.ToJsonString());
            refused.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal([field], body.ToJsonString());
        }

        var over = await api.SendJsonAsync(HttpMethod.Post, path, token, new JsonObject { ["amount"] = "92.01", ["method"] = "cash" });
        over.Body["errors"]!["amount"]![0]!.GetValue<string>().Should().Be("The amount is more than the vendor's balance");

        var paid = await api.SendJsonAsync(HttpMethod.Post, path, token, new JsonObject { ["amount"] = "40.50", ["method"] = "bank_transfer", ["reference"] = "TRX-2", ["note"] = "December" });
        paid.Status.Should().Be(HttpStatusCode.OK);
        paid.Body["message"]!.GetValue<string>().Should().Be("Payout recorded");
        paid.Body["data"]!["balance"]!.GetValue<double>().Should().Be(51.5);
        await using (var db = api.CreateContext())
        {
            var accountant = await db.Users.Where(u => u.Email == "accountant@ewan.test").Select(u => u.Id).FirstAsync(Ct);
            var payout = await db.VendorPayouts.SingleAsync(p => p.ProviderUserId == vendor.Id && p.Reference == "TRX-2", Ct);
            (payout.Amount, payout.Method, payout.Note, payout.RecordedByUserId).Should().Be((40.50m, "bank_transfer", "December", accountant));
            var entry = await db.VendorLedgerEntries.SingleAsync(e => e.VendorPayoutId == payout.Id, Ct);
            (entry.Type, entry.Amount, entry.SourceKey).Should().Be(("payout", -40.50m, $"payout:{payout.Id}"));
        }

        // Two payouts at once that each fit the balance but not together: exactly one is recorded.
        var both = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            api.SendJsonAsync(HttpMethod.Post, path, token, new JsonObject { ["amount"] = "30", ["method"] = "cash" })));
        both.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity]);
        await using (var db = api.CreateContext())
        {
            (await db.VendorLedgerEntries.Where(e => e.ProviderUserId == vendor.Id).SumAsync(e => e.Amount, Ct)).Should().Be(21.5m, "never below zero");
        }
    }

    [Fact]
    public async Task Staff_without_the_accounting_keys_are_refused_and_every_staff_member_reads_the_lookups()
    {
        var vendor = await VendorAsync(withHistory: false);
        var noRole = await StaffWithoutRoleAsync();
        foreach (var (method, path) in new[]
        {
            (HttpMethod.Get, "/api/dashboard/accounting/vendors"), (HttpMethod.Get, $"/api/dashboard/accounting/vendors/{vendor.Id}"),
            (HttpMethod.Post, $"/api/dashboard/accounting/vendors/{vendor.Id}/payouts"),
        })
        {
            (await api.SendJsonAsync(method, path, noRole, new JsonObject())).Status.Should().Be(HttpStatusCode.Forbidden, path);
        }

        var accountant = await AccountantAsync();
        long country, city;
        await using (var db = api.CreateContext())
        {
            var first = await db.Cities.Select(c => new { c.CountryId, c.Id }).FirstAsync(Ct);
            (country, city) = (first.CountryId, first.Id);
        }

        foreach (var path in new[]
        {
            "/api/dashboard/countries_without_pagination", $"/api/dashboard/country/{country}/cities", "/api/dashboard/cities_without_pagination",
            $"/api/dashboard/city/{city}/districts", "/api/dashboard/districts_without_pagination", "/api/dashboard/category_tree",
        })
        {
            (await api.SendJsonAsync(HttpMethod.Get, path, accountant)).Status.Should().Be(HttpStatusCode.OK, path);
            (await api.SendJsonAsync(HttpMethod.Get, path, noRole)).Status.Should().Be(HttpStatusCode.OK, path);
        }

        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/countries", accountant)).Status.Should().Be(HttpStatusCode.Forbidden, "the Countries screen keeps its key");
        (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/countries/{country}", accountant)).Status.Should().Be(HttpStatusCode.Forbidden);
    }

    private static readonly string[] FigureKeys = ["orders_count", "orders_total", "delivered_count", "sales", "commission", "returns", "cash_collected", "paid", "balance"];

    private static List<double> Figures(JsonNode row) => [.. FigureKeys.Select(k => row[k]!.GetValue<double>())];

    private async Task<JsonNode> RowAsync(string token, string query)
    {
        var list = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/accounting/vendors?" + query, token);
        list.Status.Should().Be(HttpStatusCode.OK);
        return list.Body["data"]!.AsArray().Should().ContainSingle().Subject!;
    }

    private Task<string> AccountantAsync() => api.TokenForAsync(u => u.Email == "accountant@ewan.test");

    private async Task<string> StaffWithoutRoleAsync()
    {
        await using var db = api.CreateContext();
        var phone = "59" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var staff = new User { AccountType = AccountTypes.Staff, FullName = "No role", PhoneCode = "966", Phone = phone, IsActive = true, Email = $"norole{phone}@ewan.test" };
        db.Users.Add(staff);
        await db.SaveChangesAsync(Ct);
        return await api.TokenForAsync(u => u.Id == staff.Id);
    }

    /// <summary>
    /// A new store. With history: March — one order taken (200) and one cancelled, sale 100, commission −10, return −20 /
    /// +2, cash 80 corrected to 90, payout 30 (TRX-1); January — one order taken (60) and its sale 50. Balance 92.
    /// </summary>
    private async Task<(long Id, string Name, string Store)> VendorAsync(bool withHistory)
    {
        await using var db = api.CreateContext();
        var tag = Guid.NewGuid().ToString("N")[..10];
        var phone = "57" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var user = new User { AccountType = AccountTypes.Provider, FullName = "Vendor " + tag, PhoneCode = "966", Phone = phone, IsActive = true, Provider = new Provider { StoreName = "Store" + tag } };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        if (!withHistory)
        {
            return (user.Id, user.FullName, user.Provider!.StoreName!);
        }

        async Task<Order> Copy(string status, decimal total, DateTime at)
        {
            var order = await db.Orders.AsNoTracking().OrderBy(o => o.Id).FirstAsync(Ct);
            order.Id = 0;
            order.ProviderUserId = user.Id;
            order.Status = status;
            order.Total = total;
            order.CreatedAt = at;
            order.ReceiptCode = "F04" + Guid.NewGuid().ToString("N")[..9];
            db.Orders.Add(order);
            return order;
        }

        var march = await Copy("delivered", 200, InMarch);
        await Copy("client_cancel", 999, InMarch);
        var january = await Copy("delivered", 60, InJanuary);
        await db.SaveChangesAsync(Ct);

        var accountant = await db.Users.Where(u => u.Email == "accountant@ewan.test").Select(u => u.Id).FirstAsync(Ct);
        var payout = new VendorPayout { ProviderUserId = user.Id, Amount = 30, Method = "bank_transfer", Reference = "TRX-1", RecordedByUserId = accountant, CreatedAt = InMarch.AddHours(5) };
        db.VendorPayouts.Add(payout);
        var first = new CashCollection { OrderId = march.Id, ExpectedAmount = 200, CollectedAmount = 80, CollectedAt = InMarch, RecordedByUserId = accountant };
        db.CashCollections.Add(first);
        await db.SaveChangesAsync(Ct);
        db.CashCollections.Add(new CashCollection { OrderId = march.Id, ExpectedAmount = 200, CollectedAmount = 90, CollectedAt = InMarch, RecordedByUserId = accountant, CorrectsCollectionId = first.Id });

        VendorLedgerEntry Entry(string type, decimal amount, DateTime at, long? orderId) =>
            new() { ProviderUserId = user.Id, Type = type, Amount = amount, OrderId = orderId, CreatedAt = at, SourceKey = $"{type}:{Guid.NewGuid():N}" };
        db.VendorLedgerEntries.AddRange(
            Entry("sale", 100, InMarch, march.Id), Entry("commission", -10, InMarch.AddHours(1), march.Id),
            Entry("sale_reversal", -20, InMarch.AddHours(2), march.Id), Entry("commission_reversal", 2, InMarch.AddHours(3), march.Id),
            Entry("sale", 50, InJanuary, january.Id));
        var payoutEntry = Entry("payout", -30, InMarch.AddHours(5), null);
        payoutEntry.VendorPayoutId = payout.Id;
        db.VendorLedgerEntries.Add(payoutEntry);
        await db.SaveChangesAsync(Ct);
        return (user.Id, user.FullName, user.Provider!.StoreName!);
    }
}
