namespace Ewan.Application.Identity;

/// <summary>
/// Design D27: Laravel's bcrypt hasher (<c>config/hashing.php</c>: bcrypt, rounds 10). New hashes are <c>$2y$10$…</c>
/// (what PHP <c>password_hash</c> writes, so Laravel verifies them after a rollback); verification accepts every bcrypt
/// revision and cost as <c>password_verify</c> does; an empty or non-bcrypt hash never matches.
/// </summary>
public static partial class LaravelPasswordHasher
{
    public const int Rounds = 10;

    public static string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        return BCrypt.Net.BCrypt.HashPassword(password, BCrypt.Net.BCrypt.GenerateSalt(Rounds, 'y'));
    }

    /// <summary><c>crypt($password, $salt)</c> for a full <c>$2y$NN$&lt;22 chars&gt;</c> salt (parity tests and fixtures).</summary>
    public static string HashWithSalt(string password, string salt)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(salt);
        return BCrypt.Net.BCrypt.HashPassword(password, salt);
    }

    /// <summary><c>Hash::check</c>: false for a null/empty hash, else <c>password_verify</c>.</summary>
    public static bool Check(string password, string? hash)
    {
        ArgumentNullException.ThrowIfNull(password);
        // password_verify answers false for anything crypt() cannot use as a bcrypt hash; BCrypt.Net would throw.
        return hash is not null && BcryptHash().IsMatch(hash) && BCrypt.Net.BCrypt.Verify(password, hash);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\$2[abxy]\$(0[4-9]|[12][0-9]|3[01])\$[./A-Za-z0-9]{53}$")]
    private static partial System.Text.RegularExpressions.Regex BcryptHash();
}
