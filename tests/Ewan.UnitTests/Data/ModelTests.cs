using Ewan.Domain.Model;
using Ewan.Infrastructure;
using Ewan.Infrastructure.Data;
using Ewan.Infrastructure.Persistence;
using Ewan.Infrastructure.Persistence.Connection;
using Ewan.Infrastructure.Persistence.Session;
using Microsoft.EntityFrameworkCore;

namespace Ewan.UnitTests.Data;

/// <summary>R-01: the new model's defaults and naming rules.</summary>
[Trait("Category", "R01")]
public sealed class ModelTests
{
    public static TheoryData<Type> ModelTypes()
    {
        var data = new TheoryData<Type>();
        foreach (var type in typeof(Entity).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(Entity).Namespace && t is { IsClass: true, IsAbstract: false } && t.GetConstructor(Type.EmptyTypes) is not null)
            .OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            data.Add(type);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ModelTypes))]
    public void Every_model_type_constructs_with_non_null_collections(Type type)
    {
        var instance = Activator.CreateInstance(type)!;

        foreach (var property in type.GetProperties().Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(List<>)))
        {
            property.GetValue(instance).Should().NotBeNull($"{type.Name}.{property.Name} is a navigation collection");
        }
    }

    [Fact]
    public void Business_defaults_match_the_design()
    {
        var order = new Order();
        order.Status.Should().Be("pending");
        order.IsPayment.Should().Be("not_paid");
        new Payment().Status.Should().Be("initiated");
        new Refund().Status.Should().Be("requested");
        new Product().VerificationStatus.Should().Be("pending");
        new Coupon().Audience.Should().Be("everyone");
        new User().AccountType.Should().Be(AccountTypes.Client);
        new Withdrawal().Status.Should().Be("pending");
        new DeliveryAgent().IsActive.Should().BeTrue();
    }

    [Fact]
    public void New_and_legacy_contexts_build_their_models_in_either_order_in_one_process()
    {
        // Regression: sharing EF's internal services let the first-built context fix the tinyint(1) mapping for both.
        const string connection = "Server=localhost;Database=model_only;User=u;Password=p";
        var app = new DbContextOptionsBuilder<AppDbContext>();
        AppDbContextFactory.Configure(app, connection);
        var legacy = new DbContextOptionsBuilder<EwanDbContext>();
        Ewan.Infrastructure.DependencyInjection.ConfigureEwanDbContext(legacy, new EwanConnectionString(connection), new LaravelSessionInterceptor());

        using var newFirst = new AppDbContext(app.Options);
        newFirst.Model.FindEntityType(typeof(User))!.FindProperty(nameof(User.IsActive))!.GetColumnType().Should().Be("tinyint(1)");
        using var legacySecond = new EwanDbContext(legacy.Options);
        legacySecond.Model.GetEntityTypes().Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("OrderStatusHistory", "order_status_history")]
    [InlineData("ProviderListingVariant", "provider_listing_variant")]
    [InlineData("A", "a")]
    public void Snake_cases_pascal_names(string name, string expected) => AppDbContext.Snake(name).Should().Be(expected);

    [Theory]
    [InlineData("user", "users")]
    [InlineData("address", "addresses")]
    [InlineData("search", "searches")]
    [InlineData("crash", "crashes")]
    [InlineData("box", "boxes")]
    [InlineData("category", "categories")]
    [InlineData("vendor_ledger_entry", "vendor_ledger_entries")]
    [InlineData("day", "days")]
    [InlineData("y", "ys")]
    public void Pluralises_table_names(string name, string expected) => AppDbContext.Plural(name).Should().Be(expected);
}
