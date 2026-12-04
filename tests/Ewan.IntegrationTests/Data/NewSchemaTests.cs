using Ewan.Domain.Model;
using Ewan.Infrastructure;
using Ewan.Infrastructure.Data;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Ewan.IntegrationTests.Data;

/// <summary>A fresh MySQL 8 with the R-01 migrations applied.</summary>
public sealed class NewSchemaFixture : IAsyncLifetime
{
    private readonly MySqlContainerFixture _mysql = new();

    public SteppedClock Clock { get; } = new(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));

    public AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        AppDbContextFactory.Configure(options, _mysql.ConnectionString).AddInterceptors(new TimestampInterceptor(Clock));
        return new AppDbContext(options.Options);
    }

    public async ValueTask InitializeAsync()
    {
        await _mysql.InitializeAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => _mysql.DisposeAsync();
}

/// <summary>A test clock that moves only when told to.</summary>
public sealed class SteppedClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>R-01: the new schema enforces the approved design rules (docs/design/R-01-schema-design.md §3, §7–§9).</summary>
[Trait("Category", "R01")]
public sealed class NewSchemaTests(NewSchemaFixture db) : IClassFixture<NewSchemaFixture>
{
    private static int _sequence;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Unique(string prefix) => prefix + Interlocked.Increment(ref _sequence).ToString(System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Migrations_apply_cleanly_and_match_the_model()
    {
        await using var context = db.CreateContext();

        (await context.Database.GetPendingMigrationsAsync(Ct)).Should().BeEmpty();
        (await context.Database.GetAppliedMigrationsAsync(Ct)).Should().Equal(context.Database.GetMigrations())
            .And.Contain(m => m.EndsWith("_InitialSchema", StringComparison.Ordinal));
        context.Database.HasPendingModelChanges().Should().BeFalse("every model change needs a migration");
        var tables = await context.Database.SqlQueryRaw<string>(
            "SELECT TABLE_NAME AS Value FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME <> '__EFMigrationsHistory'")
            .ToListAsync(Ct);
        tables.Should().HaveCount(81).And.Contain(["users", "orders", "payments", "vendor_ledger_entries", "cash_collections", "delivery_agents", "returns"]);
        var charsets = await context.Database.SqlQueryRaw<string>(
            "SELECT DISTINCT CHARACTER_SET_NAME AS Value FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND CHARACTER_SET_NAME IS NOT NULL AND COLUMN_TYPE <> 'char(36)' AND TABLE_NAME <> '__EFMigrationsHistory'")
            .ToListAsync(Ct);
        charsets.Should().Equal("utf8mb4");
    }

    [Fact]
    public async Task Phone_and_email_are_unique_among_live_users_only()
    {
        var phone = Unique("5");
        var email = Unique("u") + "@test.local";
        await using (var context = db.CreateContext())
        {
            context.Users.Add(NewUser(AccountTypes.Client, phone, email));
            await context.SaveChangesAsync(Ct);
        }

        await SaveFails(NewUser(AccountTypes.Client, phone, null), "same account type and phone");
        await SaveFails(NewUser(AccountTypes.Provider, Unique("5"), email), "same email");

        await using (var context = db.CreateContext())
        {
            // The same phone under another account type is allowed (design §3.1).
            context.Users.Add(NewUser(AccountTypes.Provider, phone, null));
            var first = await context.Users.SingleAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Client, Ct);
            first.DeletedAt = db.Clock.GetUtcNow().UtcDateTime;
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = db.CreateContext())
        {
            // Soft-deleted rows free their phone and email (§8.3) and disappear from queries.
            context.Users.Add(NewUser(AccountTypes.Client, phone, email));
            await context.SaveChangesAsync(Ct);
            (await context.Users.CountAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Client, Ct)).Should().Be(1);
            (await context.Users.IgnoreQueryFilters().CountAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Client, Ct)).Should().Be(2);
        }
    }

    [Fact]
    public async Task Timestamps_are_stamped_on_insert_and_update()
    {
        await using var context = db.CreateContext();
        var agent = new DeliveryAgent { Name = "Agent", Phone = Unique("7") };
        context.DeliveryAgents.Add(agent);
        await context.SaveChangesAsync(Ct);
        var created = db.Clock.GetUtcNow().UtcDateTime;
        agent.CreatedAt.Should().Be(created);
        agent.UpdatedAt.Should().Be(created);

        db.Clock.Advance(TimeSpan.FromMinutes(5));
        agent.Name = "Renamed";
        await context.SaveChangesAsync(Ct);

        agent.CreatedAt.Should().Be(created);
        agent.UpdatedAt.Should().Be(created.AddMinutes(5));
    }

    [Fact]
    [Trait("Category", "R02")]
    public async Task Explicit_insert_times_are_kept()
    {
        await using var context = db.CreateContext();
        var at = new DateTime(2026, 11, 3, 8, 0, 0, DateTimeKind.Utc);
        var agent = new DeliveryAgent { Name = "Imported", Phone = Unique("7"), CreatedAt = at };
        context.DeliveryAgents.Add(agent);
        await context.SaveChangesAsync(Ct);

        agent.CreatedAt.Should().Be(at);
        agent.UpdatedAt.Should().Be(at);
    }

    [Fact]
    public async Task Translations_are_unique_per_locale_and_go_with_their_parent_while_other_children_restrict()
    {
        long countryId;
        await using (var context = db.CreateContext())
        {
            var country = new Country { PhoneCode = Unique("+") };
            country.Translations.Add(new CountryTranslation { Locale = "ar", Name = "السعودية" });
            country.Translations.Add(new CountryTranslation { Locale = "en", Name = "Saudi Arabia" });
            context.Countries.Add(country);
            await context.SaveChangesAsync(Ct);
            countryId = country.Id;
        }

        await SaveFails(new CountryTranslation { CountryId = countryId, Locale = "en", Name = "Duplicate" }, "one row per locale");

        await using (var context = db.CreateContext())
        {
            context.Cities.Add(new City { CountryId = countryId });
            await context.SaveChangesAsync(Ct);
        }

        // A referenced country cannot be deleted (restrict) …
        await using (var context = db.CreateContext())
        {
            var act = () => context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM countries WHERE id = {countryId}", Ct);
            await act.Should().ThrowAsync<Exception>();
        }

        // … but once its cities are gone, deleting it removes its translations (cascade).
        await using (var context = db.CreateContext())
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM cities WHERE country_id = {countryId}", Ct);
            await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM countries WHERE id = {countryId}", Ct);
            (await context.Set<CountryTranslation>().CountAsync(t => t.CountryId == countryId, Ct)).Should().Be(0);
        }
    }

    [Fact]
    public async Task Money_operations_cannot_be_recorded_twice()
    {
        var (client, provider, order) = await NewOrder();
        var key = Unique("pay-");
        await using (var context = db.CreateContext())
        {
            var payment = new Payment
            {
                Purpose = "order",
                OrderId = order,
                UserId = client,
                Method = "card",
                Amount = 100m,
                Status = "captured",
                Scope = "order",
                GatewayProvider = "moyasar",
                GatewayReference = key,
                IdempotencyKey = key,
            };
            payment.Allocations.Add(new PaymentAllocation { OrderId = order, Amount = 100m });
            context.Payments.Add(payment);
            context.VendorLedgerEntries.Add(new VendorLedgerEntry { ProviderUserId = provider, Type = "sale", Amount = 90m, OrderId = order, SourceKey = key + ":sale" });
            context.PaymentEvents.Add(new PaymentEvent { GatewayProvider = "moyasar", EventId = key, Payload = "{}" });
            await context.SaveChangesAsync(Ct);
            context.Refunds.Add(new Refund { PaymentId = payment.Id, Amount = 10m, OperationKey = key + ":refund" });
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = db.CreateContext())
        {
            var paymentId = await context.Payments.Where(p => p.IdempotencyKey == key).Select(p => p.Id).SingleAsync(Ct);
            await SaveFails(new Payment { Purpose = "order", UserId = client, Method = "card", IdempotencyKey = key }, "idempotency key");
            await SaveFails(new Payment { Purpose = "order", UserId = client, Method = "card", IdempotencyKey = Unique("k"), GatewayProvider = "moyasar", GatewayReference = key }, "gateway transaction id");
            await SaveFails(new PaymentAllocation { PaymentId = paymentId, OrderId = order, Amount = 1m }, "one allocation per order");
            await SaveFails(new Refund { PaymentId = paymentId, Amount = 1m, OperationKey = key + ":refund" }, "refund operation key");
            await SaveFails(new VendorLedgerEntry { ProviderUserId = provider, Type = "sale", Amount = 90m, SourceKey = key + ":sale" }, "ledger source key");
            await SaveFails(new PaymentEvent { GatewayProvider = "moyasar", EventId = key, Payload = "{}" }, "gateway event id");
        }
    }

    [Fact]
    public async Task Orders_have_unique_receipt_codes_and_keep_decimal_money_and_polygons()
    {
        var (_, _, orderId) = await NewOrder();
        await using (var context = db.CreateContext())
        {
            var order = await context.Orders.SingleAsync(o => o.Id == orderId, Ct);
            order.Total.Should().Be(115.05m);
            order.VatPercentage.Should().Be(15.00m);
            await SaveFails(
                new Order { CheckoutId = order.CheckoutId, UserId = order.UserId, ProviderUserId = order.ProviderUserId, ReceiptCode = order.ReceiptCode },
                "receipt code");
        }

        var area = new Polygon(new LinearRing([new(46.6, 24.7), new(46.8, 24.7), new(46.8, 24.9), new(46.6, 24.7)])) { SRID = 0 };
        long cityId;
        await using (var context = db.CreateContext())
        {
            var country = new Country { PhoneCode = Unique("+") };
            context.Countries.Add(country);
            await context.SaveChangesAsync(Ct);
            var city = new City { CountryId = country.Id, Area = area, ShippingPrice = 25.5m, IsShipping = true };
            context.Cities.Add(city);
            await context.SaveChangesAsync(Ct);
            cityId = city.Id;
        }

        await using (var context = db.CreateContext())
        {
            var city = await context.Cities.SingleAsync(c => c.Id == cityId, Ct);
            city.Area!.EqualsExact(area).Should().BeTrue();
            city.ShippingPrice.Should().Be(25.5m);
        }
    }

    [Fact]
    public async Task Migrations_roll_back_to_an_empty_database()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        var probe = new MySqlContainerFixture();
        await probe.InitializeAsync();
        try
        {
            AppDbContextFactory.Configure(options, probe.ConnectionString);
            await using var context = new AppDbContext(options.Options);
            await context.Database.MigrateAsync(Ct);
            await context.Database.MigrateAsync("0", Ct);

            var left = await context.Database.SqlQueryRaw<string>(
                "SELECT TABLE_NAME AS Value FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME <> '__EFMigrationsHistory'")
                .ToListAsync(Ct);
            left.Should().BeEmpty();
        }
        finally
        {
            await probe.DisposeAsync();
        }
    }

    private static User NewUser(string accountType, string phone, string? email) =>
        new() { AccountType = accountType, FullName = "Test " + phone, PhoneCode = "+966", Phone = phone, Email = email, IsActive = true };

    private async Task<(long Client, long Provider, long Order)> NewOrder()
    {
        await using var context = db.CreateContext();
        var client = NewUser(AccountTypes.Client, Unique("5"), null);
        var provider = NewUser(AccountTypes.Provider, Unique("5"), null);
        context.Users.AddRange(client, provider);
        await context.SaveChangesAsync(Ct);
        var checkout = new Checkout { UserId = client.Id, Code = Unique("CHK") };
        context.Checkouts.Add(checkout);
        await context.SaveChangesAsync(Ct);
        var order = new Order
        {
            CheckoutId = checkout.Id,
            UserId = client.Id,
            ProviderUserId = provider.Id,
            PayType = "card",
            ItemsTotal = 100m,
            VatPercentage = 15m,
            VatPrice = 15.05m,
            Total = 115.05m,
            ReceiptCode = Unique("R"),
        };
        context.Orders.Add(order);
        await context.SaveChangesAsync(Ct);
        checkout.RepresentativeOrderId = order.Id;
        await context.SaveChangesAsync(Ct);
        return (client.Id, provider.Id, order.Id);
    }

    private async Task SaveFails(object row, string because)
    {
        await using var context = db.CreateContext();
        context.Add(row);
        var act = () => context.SaveChangesAsync(Ct);
        await act.Should().ThrowAsync<DbUpdateException>(because);
    }
}
