using Ewan.Domain.Model;
using Ewan.Infrastructure.Identity;
using Ewan.IntegrationTests.Data;

namespace Ewan.IntegrationTests.Identity;

/// <summary>R-04 US1: the guard's user lookup reads the new schema; a soft-deleted account is not found.</summary>
[Trait("Category", "R04")]
public sealed class UserDirectoryTests(NewSchemaFixture db) : IClassFixture<NewSchemaFixture>
{
    [Fact]
    public async Task Finds_live_users_by_id_only()
    {
        var ct = TestContext.Current.CancellationToken;
        var live = new User { FullName = "Ahmed Client", PhoneCode = "966", Phone = "590000001", IsActive = true };
        var deleted = new User { FullName = "Gone", PhoneCode = "966", Phone = "590000002", DeletedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) };
        await using (var arrange = db.CreateContext())
        {
            arrange.Users.AddRange(live, deleted);
            await arrange.SaveChangesAsync(ct);
        }

        await using var context = db.CreateContext();
        var directory = new UserDirectory(context);

        (await directory.FindByIdAsync((ulong)live.Id, ct))!.FullName.Should().Be("Ahmed Client");
        (await directory.FindByIdAsync((ulong)deleted.Id, ct)).Should().BeNull("a deleted account's token is a guest (FE-2)");
        (await directory.FindByIdAsync(999_999, ct)).Should().BeNull();
        (await directory.FindByIdAsync(ulong.MaxValue, ct)).Should().BeNull();
    }
}
