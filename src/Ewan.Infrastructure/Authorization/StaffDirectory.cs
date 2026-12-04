using Ewan.Application.Authorization;
using Ewan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Infrastructure.Authorization;

/// <summary>Staff facts from the new schema: account type, status, the one role (R-01 §7.4) and its permission keys.</summary>
public sealed class StaffDirectory(AppDbContext db) : IStaffDirectory
{
    public async Task<StaffFacts?> FindAsync(ulong userId, CancellationToken cancellationToken)
    {
        if (userId > long.MaxValue)
        {
            return null;
        }

        var id = (long)userId;
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new { u.AccountType, u.IsActive, u.IsBanned, u.RoleId, Slug = u.Role != null ? u.Role.Slug : null })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return null;
        }

        var keys = user.RoleId is null
            ? []
            : await db.RolePermissions.AsNoTracking()
                .Where(rp => rp.RoleId == user.RoleId)
                .Join(db.Permissions, rp => rp.PermissionId, p => p.Id, (_, p) => p.BackRouteName)
                .ToListAsync(cancellationToken);
        return new StaffFacts(user.AccountType, user.IsActive, user.IsBanned, user.Slug, keys.ToHashSet(StringComparer.Ordinal));
    }
}
