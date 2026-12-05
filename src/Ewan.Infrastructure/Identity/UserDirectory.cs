using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Infrastructure.Identity;

public sealed class UserDirectory(AppDbContext db) : IUserDirectory
{
    public Task<User?> FindByIdAsync(ulong id, CancellationToken cancellationToken) =>
        id > long.MaxValue
            ? Task.FromResult<User?>(null)
            : db.Users.FirstOrDefaultAsync(u => u.Id == (long)id, cancellationToken);
}
