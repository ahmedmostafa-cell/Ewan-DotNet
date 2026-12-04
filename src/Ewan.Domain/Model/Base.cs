namespace Ewan.Domain.Model;

/// <summary>Every table has a bigint id and UTC creation/update times (R-01 §3).</summary>
public abstract class Entity
{
    public long Id { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>One language row of bilingual content (<c>locale</c> ∈ ar/en, unique per parent and locale).</summary>
public abstract class Translation
{
    public long Id { get; set; }

    public string Locale { get; set; } = "";
}

/// <summary>Rows that can be soft-deleted (R-01 §2: users, products, variants, categories only).</summary>
public interface ISoftDeletable
{
    DateTime? DeletedAt { get; set; }
}

/// <summary>Account kinds (R-01 §3.1). Staff = dashboard users; their permissions come from their one role.</summary>
public static class AccountTypes
{
    public const string Client = "client";
    public const string Provider = "provider";
    public const string Staff = "staff";
}
