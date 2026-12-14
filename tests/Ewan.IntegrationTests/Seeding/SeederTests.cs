using Ewan.Application.Orders;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Data;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Seeding;

/// <summary>A fresh MySQL 8 reset and seeded once (small scale, seed 42).</summary>
public sealed class SeededDatabaseFixture : IAsyncLifetime
{
    private readonly MySqlContainerFixture _mysql = new();

    public SeedReport Report { get; private set; } = null!;

    public AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        AppDbContextFactory.Configure(options, _mysql.ConnectionString);
        return new AppDbContext(options.Options);
    }

    public string ConnectionString => _mysql.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        await _mysql.InitializeAsync();
        Report = await SimulationSeeder.ResetAndSeedAsync(_mysql.ConnectionString, SeedOptions.For(SeedScale.Small, 42), TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => _mysql.DisposeAsync();
}

/// <summary>R-02: the seeded system is complete and its numbers add up (spec FR-004…FR-008).</summary>
[Trait("Category", "R02")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class SeederTests(SeededDatabaseFixture db) : IClassFixture<SeededDatabaseFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] Delivered = ["delivered", "finished"];

    [Fact]
    [Trait("Category", "G07")]
    public async Task G07_every_variant_has_an_order_limit_and_every_rating_title_follows_its_stars()
    {
        await using var context = db.CreateContext();
        await SeedLimitsAndTitles.EveryVariantHasTheOrderLimitAsync(context, Ct);
        await SeedLimitsAndTitles.EveryRatingTitleFollowsItsStarsAsync(context, Ct);
    }

    [Fact]
    public async Task Every_role_status_pay_type_and_coupon_audience_is_present()
    {
        await using var context = db.CreateContext();

        (await context.Users.Select(u => u.AccountType).Distinct().ToListAsync(Ct)).Should().BeEquivalentTo(["client", "provider", "staff"]);
        (await context.Roles.Select(r => r.Slug).ToListAsync(Ct)).Should().Contain(["superadmin", "admin", "accountant"]);
        (await context.Orders.Select(o => o.Status).Distinct().ToListAsync(Ct)).Should().BeEquivalentTo(
            ["pending", "preparing", "exit_from_the_store", "in_the_way", "delivered", "finished", "client_cancel", "provider_reject", "provider_cancel"]);
        (await context.Orders.Select(o => o.PayType).Distinct().ToListAsync(Ct)).Should().BeEquivalentTo(["wallet", "card", "cash", "tabby", "tamara"]);
        (await context.Coupons.Select(c => c.Audience).Distinct().ToListAsync(Ct)).Should().BeEquivalentTo(["everyone", "users", "segments"]);
        (await context.Products.Where(p => p.RevisionOfProductId != null).Select(p => p.VerificationStatus).Distinct().ToListAsync(Ct))
            .Should().BeEquivalentTo(["pending", "rejected"]);
        (await context.Returns.CountAsync(Ct)).Should().BePositive();
        (await context.ReturnItems.CountAsync(Ct)).Should().BePositive();
        (await context.ReturnImages.CountAsync(Ct)).Should().BePositive();
        (await context.CartItems.CountAsync(Ct)).Should().BePositive();
        (await context.Favourites.CountAsync(Ct)).Should().BePositive();
        (await context.VendorPayouts.CountAsync(Ct)).Should().BePositive();
        (await context.Refunds.CountAsync(Ct)).Should().BePositive();
        (await context.Notifications.CountAsync(Ct)).Should().BePositive();
        (await context.ContentBlocks.Select(c => c.Type).Distinct().ToListAsync(Ct)).Should().BeEquivalentTo(["about", "terms", "privacy"]);
    }

    [Fact]
    public async Task Order_totals_follow_laravels_rules()
    {
        await using var context = db.CreateContext();
        var orders = await context.Orders.Include(o => o.Items).ToListAsync(Ct);

        orders.Should().NotBeEmpty().And.AllSatisfy(o =>
        {
            o.Items.Should().NotBeEmpty();
            o.ItemsTotal.Should().Be(o.Items.Sum(i => i.TotalPrice));
            o.Items.Should().AllSatisfy(i => i.TotalPrice.Should().Be(i.Price * i.Quantity));
            var expected = OrderMath.Totals(o.ItemsTotal, o.Discount, o.ShippingPrice, o.VatPercentage);
            o.VatPrice.Should().Be(expected.VatPrice);
            o.Total.Should().Be(expected.Total);
        });
    }

    [Fact]
    public async Task Paid_means_fully_paid_and_unpaid_means_nothing_captured()
    {
        await using var context = db.CreateContext();
        var orders = await context.Orders.ToListAsync(Ct);
        var allocated = await context.PaymentAllocations
            .Join(context.Payments.Where(p => p.Status == "captured"), a => a.PaymentId, p => p.Id, (a, _) => a)
            .GroupBy(a => a.OrderId).Select(g => new { g.Key, Sum = g.Sum(a => a.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, Ct);
        var cash = await context.CashCollections.GroupBy(c => c.OrderId).Select(g => new { g.Key, Sum = g.Sum(c => c.CollectedAmount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, Ct);

        foreach (var order in orders)
        {
            var received = allocated.GetValueOrDefault(order.Id) + cash.GetValueOrDefault(order.Id);
            if (order.IsPayment == "paid")
            {
                received.Should().Be(order.Total, $"order {order.Id} ({order.PayType}, {order.Status}) is paid");
            }
            else
            {
                received.Should().Be(0m, $"order {order.Id} is not paid");
            }
        }

        orders.Where(o => o.PayType == "cash" && Delivered.Contains(o.Status)).Should().AllSatisfy(o => o.IsPayment.Should().Be("paid"));
        (await context.Payments.CountAsync(p => p.Status == "failed", Ct)).Should().BePositive("abandoned card payments are part of a realistic history");
    }

    [Fact]
    public async Task Delivered_orders_post_sale_and_commission_and_payouts_never_exceed_earnings()
    {
        await using var context = db.CreateContext();
        var orders = await context.Orders.ToListAsync(Ct);
        var ledger = await context.VendorLedgerEntries.ToListAsync(Ct);

        foreach (var order in orders)
        {
            var entries = ledger.Where(e => e.OrderId == order.Id && e.ReturnId == null).ToList();
            if (Delivered.Contains(order.Status))
            {
                entries.Should().ContainSingle(e => e.Type == "sale").Which.Amount.Should().Be(order.ItemsTotal);
                entries.Should().ContainSingle(e => e.Type == "commission").Which.Amount.Should().Be(-OrderMath.Commission(order.ItemsTotal, order.AppPercentage));
                entries.Should().AllSatisfy(e => e.ProviderUserId.Should().Be(order.ProviderUserId));
            }
            else
            {
                entries.Should().BeEmpty($"order {order.Id} is {order.Status}");
            }
        }

        ledger.Where(e => e.Type is "sale_reversal" or "commission_reversal").Should().AllSatisfy(e => e.ReversesEntryId.Should().NotBeNull());
        ledger.GroupBy(e => e.ProviderUserId).Should().AllSatisfy(g => g.Sum(e => e.Amount).Should().BeGreaterThanOrEqualTo(0m));
        (await context.VendorPayouts.SumAsync(p => p.Amount, Ct)).Should().Be(-ledger.Where(e => e.Type == "payout").Sum(e => e.Amount));
    }

    [Fact]
    public async Task Wallet_balances_equal_their_transaction_chain()
    {
        await using var context = db.CreateContext();
        var wallets = await context.Wallets.ToListAsync(Ct);
        var transactions = await context.WalletTransactions.OrderBy(t => t.Id).ToListAsync(Ct);

        wallets.Should().NotBeEmpty().And.AllSatisfy(w =>
        {
            var chain = transactions.Where(t => t.WalletId == w.Id).ToList();
            var balance = 0m;
            foreach (var t in chain)
            {
                t.BalanceBefore.Should().Be(balance);
                t.BalanceAfter.Should().Be(t.Type is "charge" or "refund" ? balance + t.Amount : balance - t.Amount);
                t.BalanceAfter.Should().BeGreaterThanOrEqualTo(0m);
                balance = t.BalanceAfter;
            }

            w.Balance.Should().Be(balance);
        });
    }

    [Fact]
    public async Task Deliveries_are_assigned_confirmed_and_coded()
    {
        await using var context = db.CreateContext();
        var orders = await context.Orders.ToListAsync(Ct);

        orders.Where(o => o.DeliveryAgentId != null).Should().NotBeEmpty().And.AllSatisfy(o => o.AssignedAt.Should().NotBeNull());
        orders.Where(o => o.DeliveryAgentId != null && Delivered.Contains(o.Status)).Should().NotBeEmpty()
            .And.AllSatisfy(o => o.ReceiptConfirmedAt.Should().NotBeNull().And.Be(o.DeliveredAt));
        orders.Where(o => Delivered.Contains(o.Status)).Should().AllSatisfy(o => o.DeliveredAt.Should().NotBeNull());
        orders.Where(o => !Delivered.Contains(o.Status)).Should().AllSatisfy(o => o.DeliveredAt.Should().BeNull());
        orders.Select(o => o.ReceiptCode).Should().OnlyHaveUniqueItems().And.AllSatisfy(c => c.Should().HaveLength(8));
        (await context.OrderStatusHistory.GroupBy(h => h.OrderId).CountAsync(Ct)).Should().Be(orders.Count);
    }

    [Fact]
    public async Task Demo_logins_exist_with_the_documented_test_password()
    {
        await using var context = db.CreateContext();

        db.Report.Logins.Select(l => l.Role).Should().BeEquivalentTo(["superadmin", "admin", "accountant", "provider", "client"]);
        foreach (var login in db.Report.Logins)
        {
            var user = await context.Users.SingleAsync(u => u.Phone == login.Phone && u.PhoneCode == login.PhoneCode, Ct);
            BCrypt.Net.BCrypt.Verify(SimulationSeeder.DemoPassword, user.Password).Should().BeTrue(login.Role);
            user.Password.Should().StartWith("$2y$", "Laravel's bcrypt prefix");
        }
    }

    [Fact]
    public void Small_scale_seeds_in_under_a_minute() => db.Report.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60));
}

/// <summary>R-02 FR-003: the same seed reproduces the same rows; another seed does not.</summary>
[Trait("Category", "R02")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class SeederDeterminismTests(SeededDatabaseFixture db) : IClassFixture<SeededDatabaseFixture>
{
    [Fact]
    public async Task The_same_seed_reproduces_the_same_database()
    {
        var ct = TestContext.Current.CancellationToken;
        string first;
        await using (var context = db.CreateContext())
        {
            first = await SeedFingerprint.ComputeAsync(context, ct);
        }

        await SimulationSeeder.ResetAndSeedAsync(db.ConnectionString, SeedOptions.For(SeedScale.Small, 42), ct);
        await using (var context = db.CreateContext())
        {
            (await SeedFingerprint.ComputeAsync(context, ct)).Should().Be(first);
        }

        await SimulationSeeder.ResetAndSeedAsync(db.ConnectionString, SeedOptions.For(SeedScale.Small, 7), ct);
        await using (var context = db.CreateContext())
        {
            (await SeedFingerprint.ComputeAsync(context, ct)).Should().NotBe(first);
        }

        // FR-002: 'seed' never adds a second simulation on top of existing data.
        var again = () => SimulationSeeder.SeedEmptyAsync(db.ConnectionString, SeedOptions.For(SeedScale.Small, 1), ct);
        await again.Should().ThrowAsync<InvalidOperationException>().WithMessage("*not empty*");
    }
}
