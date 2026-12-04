using Ewan.API;
using Ewan.Application;
using Ewan.Domain;
using Ewan.Infrastructure;
using Ewan.Infrastructure.Persistence.Session;
using Mediator;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.UnitTests.DependencyInjection;

/// <summary>Spec FR-004: one registration entry point per layer, composable and idempotent.</summary>
[Trait("Category", "S001")]
public sealed class LayerRegistrationTests
{
    private static readonly IConfiguration EmptyConfig = new ConfigurationBuilder().Build();

    [Fact]
    public void AddDomain_returns_the_same_collection()
    {
        var services = new ServiceCollection();
        services.AddDomain().Should().BeSameAs(services);
    }

    [Fact]
    public void AddApplication_registers_the_mediator_once()
    {
        var services = new ServiceCollection();

        services.AddApplication().Should().BeSameAs(services);
        var countAfterFirst = services.Count;
        services.AddApplication();

        services.Should().Contain(d => d.ServiceType == typeof(IMediator));
        services.Count.Should().Be(countAfterFirst, "a second call must not register anything again");
    }

    [Fact]
    public void AddApplication_resolves_a_mediator()
    {
        using var provider = new ServiceCollection().AddApplication().BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IMediator>().Should().NotBeNull();
    }

    [Fact]
    public void AddInfrastructure_registers_the_session_interceptor_once()
    {
        var services = new ServiceCollection();

        services.AddInfrastructure(EmptyConfig).Should().BeSameAs(services);
        services.AddInfrastructure(EmptyConfig);

        services.Count(d => d.ServiceType == typeof(LaravelSessionInterceptor)).Should().Be(1);
    }

    [Fact]
    public void AddApi_returns_the_same_collection()
    {
        var services = new ServiceCollection();
        services.AddApi().Should().BeSameAs(services);
    }

    [Fact]
    public void AddDomain_rejects_null() =>
        FluentActions.Invoking(() => ((IServiceCollection)null!).AddDomain()).Should().Throw<ArgumentNullException>();

    [Fact]
    public void AddApplication_rejects_null() =>
        FluentActions.Invoking(() => ((IServiceCollection)null!).AddApplication()).Should().Throw<ArgumentNullException>();

    [Fact]
    public void AddInfrastructure_rejects_null_services() =>
        FluentActions.Invoking(() => ((IServiceCollection)null!).AddInfrastructure(EmptyConfig)).Should().Throw<ArgumentNullException>();

    [Fact]
    public void AddInfrastructure_rejects_null_configuration() =>
        FluentActions.Invoking(() => new ServiceCollection().AddInfrastructure(null!)).Should().Throw<ArgumentNullException>();

    [Fact]
    public void AddApi_rejects_null() =>
        FluentActions.Invoking(() => ((IServiceCollection)null!).AddApi()).Should().Throw<ArgumentNullException>();
}
