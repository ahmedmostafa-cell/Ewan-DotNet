namespace Ewan.Infrastructure.Seeding;

/// <summary>R-02 FR-002: checks run before the seeder touches any database.</summary>
public static class SeedGuard
{
    public const string Reset = "reset";
    public const string Seed = "seed";

    /// <summary>A refusal message, or null when the command may run.</summary>
    public static string? Refusal(string command, bool yes, string? environment)
    {
        if (string.Equals(environment, "Production", StringComparison.OrdinalIgnoreCase))
        {
            return "Refused: the environment is Production. The seeder only runs on local or dev databases.";
        }

        return command switch
        {
            Reset => yes ? null : "Refused: reset deletes the whole database. Pass --yes to confirm.",
            Seed => null,
            _ => $"Unknown command '{command}'. Use '{Reset}' (drop, migrate, seed) or '{Seed}' (seed an empty database).",
        };
    }

    public static string? RefuseNonEmpty(int existingUsers) =>
        existingUsers == 0 ? null : $"Refused: the database is not empty ({existingUsers} users). Use 'reset --yes' to start over.";
}
