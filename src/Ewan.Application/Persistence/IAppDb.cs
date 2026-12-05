using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Ewan.Application.Persistence;

/// <summary>
/// The application database as features see it (S-016 clarification 1): the sets ported routes use plus
/// <see cref="SaveChangesAsync"/>. Implemented by Infrastructure's <c>AppDbContext</c>; grows story by story.
/// </summary>
public interface IAppDb
{
    DbSet<User> Users { get; }

    DbSet<Country> Countries { get; }

    DbSet<City> Cities { get; }

    DbSet<District> Districts { get; }

    DbSet<Provider> Providers { get; }

    DbSet<ContentBlock> ContentBlocks { get; }

    DbSet<Setting> Settings { get; }

    DbSet<Contact> Contacts { get; }

    /// <summary>A database transaction (country + cascade writes are atomic).</summary>
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Provider-specific write failures features map to Laravel bodies (classification stays in Infrastructure).</summary>
public interface IDbErrors
{
    /// <summary>A foreign key refused the delete (MySQL 1451).</summary>
    bool IsRestrictViolation(Exception exception);

    /// <summary>A unique index refused the write (MySQL 1062).</summary>
    bool IsUniqueViolation(Exception exception);
}
