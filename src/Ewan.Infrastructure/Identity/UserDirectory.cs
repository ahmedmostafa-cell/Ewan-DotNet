using Ewan.Application.Identity;
using Ewan.Domain.Entities;
using Ewan.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Infrastructure.Identity;

public sealed class UserDirectory(EwanDbContext db) : IUserDirectory
{
    public Task<User?> FindByIdAsync(ulong id, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
}
