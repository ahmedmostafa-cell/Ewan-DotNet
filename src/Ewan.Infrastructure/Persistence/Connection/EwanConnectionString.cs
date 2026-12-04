using Microsoft.Extensions.Configuration;

namespace Ewan.Infrastructure.Persistence.Connection;

/// <summary>The Ewan connection string (<c>ConnectionStrings:Ewan</c>) with <see cref="LaravelConnectionOptions"/> applied.</summary>
public sealed class EwanConnectionString
{
    public const string ConfigurationKey = "Ewan";

    public EwanConnectionString(string value) => Value = LaravelConnectionOptions.Apply(value);

    public string Value { get; }

    public static EwanConnectionString FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var raw = configuration.GetConnectionString(ConfigurationKey);
        return string.IsNullOrWhiteSpace(raw)
            ? throw new InvalidOperationException(
                $"ConnectionStrings:{ConfigurationKey} is not configured (environment variable ConnectionStrings__{ConfigurationKey}).")
            : new EwanConnectionString(raw);
    }
}
