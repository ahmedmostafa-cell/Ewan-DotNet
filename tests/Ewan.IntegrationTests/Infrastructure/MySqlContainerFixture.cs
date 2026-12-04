using Testcontainers.MySql;

namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>Disposable MySQL 8.0 configured like Laravel's compose (mysql_native_password). Never the Ewan DB.</summary>
public sealed class MySqlContainerFixture : IAsyncLifetime
{
    private readonly MySqlContainer _container = new MySqlBuilder("mysql:8.0")
        .WithCommand("--default-authentication-plugin=mysql_native_password")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public ValueTask InitializeAsync() => new(DockerRequirement.StartAsync(() => _container.StartAsync()));

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
