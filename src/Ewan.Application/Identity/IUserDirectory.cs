using Ewan.Domain.Entities;

namespace Ewan.Application.Identity;

/// <summary>
/// tymon's <c>retrieveById($payload['sub'])</c> — Eloquent <c>User::where('id', $sub)-&gt;first()</c>; the model has no
/// SoftDeletes trait applied, so <c>deleted_at</c> is not filtered. Returns the tracked entity (the guard's user).
/// </summary>
public interface IUserDirectory
{
    Task<User?> FindByIdAsync(ulong id, CancellationToken cancellationToken);
}
