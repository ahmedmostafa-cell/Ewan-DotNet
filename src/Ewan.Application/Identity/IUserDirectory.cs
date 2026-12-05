using Ewan.Domain.Model;

namespace Ewan.Application.Identity;

/// <summary>
/// tymon's <c>retrieveById($payload['sub'])</c> on the new schema (R-04): the user with that id, or null. Soft-deleted
/// users are not found (Laravel's model had no SoftDeletes, so a deleted account kept its tokens — fixed, FE-2).
/// </summary>
public interface IUserDirectory
{
    Task<User?> FindByIdAsync(ulong id, CancellationToken cancellationToken);
}
