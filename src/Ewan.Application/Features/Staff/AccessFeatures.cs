using Ewan.Application.Authorization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Staff;

public sealed record RolePage(IReadOnlyList<StaffRoleView> Items, long Total, int PerPage, int Page);

/// <summary><c>RoleController@index</c>: 25 per page, newest first.</summary>
public sealed record RolePageQuery(int Page) : IRequest<RolePage>
{
    public const int PerPage = 25;
}

/// <summary><c>RoleController@indexNotPaginated</c>.</summary>
public sealed record AllRoles : IRequest<IReadOnlyList<StaffRoleView>>;

/// <summary><c>RoleController@show</c> (404 when missing).</summary>
public sealed record FindRole(string Id) : IRequest<StaffRoleView>;

/// <summary>Store (<see cref="Id"/> null) or update (validated first, then findOrFail).</summary>
public sealed record SaveRole(string? Id, IValidationData Input, string Locale) : IRequest<bool>;

/// <summary>
/// <c>RoleController@destroy</c>: Laravel never deleted (<c>if ($role-&gt;users)</c> is always truthy). Q-05 (QC F309): a role is
/// refused only while an account holds it; otherwise it is deleted with its permission links and names. True when deleted.
/// </summary>
public sealed record DeleteRole(string Id) : IRequest<bool>;

/// <summary>A permission category with its permissions (<c>PermissionsByCategoryResource</c>).</summary>
public sealed record PermissionGroupView(long Id, string? Key, string? Icon, DateTime CreatedAt, IReadOnlyDictionary<string, string> Names,
    IReadOnlyList<StaffPermissionView> Permissions);

public sealed record PermissionGroupPage(IReadOnlyList<PermissionGroupView> Items, long Total, int PerPage, int Page);

/// <summary><c>PermissionController@index</c>: categories that have permissions, Laravel's default 15 per page.</summary>
public sealed record PermissionGroupPageQuery(int Page) : IRequest<PermissionGroupPage>
{
    public const int PerPage = 15;
}

/// <summary><c>PermissionController@indexNotPaginated</c>: newest first.</summary>
public sealed record AllPermissions : IRequest<IReadOnlyList<StaffPermissionView>>;

/// <summary>Implicit binding <c>Permission $permission</c> (404 before validation).</summary>
public sealed record FindPermissionRow(string Id) : IRequest<StaffPermissionView>;

/// <summary><c>PermissionController@store</c>: one permission per <c>front_route_names</c> entry.</summary>
public sealed record StorePermissions(IValidationData Input, string Locale) : IRequest<bool>;

/// <summary><c>PermissionController@update</c>.</summary>
public sealed record UpdatePermissionRow(string Id, IValidationData Input, string Locale) : IRequest<bool>;

/// <summary><c>PermissionController@destroy</c>.</summary>
public sealed record DeletePermissionRow(string Id) : IRequest<bool>;

/// <summary>
/// origin/release <c>Api/Dashboard/Role/RoleController</c> and <c>Permission/PermissionController</c> (S-031). The superadmin
/// role is not a Laravel role (S-030 decision 2), so the role routes do not show or edit it (S-031 decision 1).
/// </summary>
public sealed class AccessHandlers(IAppDb db) :
    IRequestHandler<RolePageQuery, RolePage>,
    IRequestHandler<AllRoles, IReadOnlyList<StaffRoleView>>,
    IRequestHandler<FindRole, StaffRoleView>,
    IRequestHandler<SaveRole, bool>,
    IRequestHandler<DeleteRole, bool>,
    IRequestHandler<PermissionGroupPageQuery, PermissionGroupPage>,
    IRequestHandler<AllPermissions, IReadOnlyList<StaffPermissionView>>,
    IRequestHandler<FindPermissionRow, StaffPermissionView>,
    IRequestHandler<StorePermissions, bool>,
    IRequestHandler<UpdatePermissionRow, bool>,
    IRequestHandler<DeletePermissionRow, bool>
{
    private static readonly string[] Locales = ["ar", "en"];

    public async ValueTask<RolePage> Handle(RolePageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var total = await Roles().LongCountAsync(cancellationToken).ConfigureAwait(false);
        var roles = await Latest(Roles()).Skip((request.Page - 1) * RolePageQuery.PerPage).Take(RolePageQuery.PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new RolePage(await AccessViews.RolesAsync(db, roles, cancellationToken).ConfigureAwait(false), total, RolePageQuery.PerPage, request.Page);
    }

    public async ValueTask<IReadOnlyList<StaffRoleView>> Handle(AllRoles request, CancellationToken cancellationToken) =>
        await AccessViews.RolesAsync(db, await Latest(Roles()).ToListAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async ValueTask<StaffRoleView> Handle(FindRole request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var role = await RoleAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return (await AccessViews.RolesAsync(db, [role], cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<bool> Handle(SaveRole request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LaravelValidator.ValidateAsync(request.Input,
        [
            new("permission_ids", "required|array"),
            new("permission_ids.*", "exists"),
            new("ar.name", "required|string|between:3,250"),
            new("en.name", "required|string|between:3,250"),
        ], request.Locale, cancellationToken,
            exists: (_, value, _, ct) =>
            {
                var id = PhpInput.IntVal(value);
                return db.Permissions.AnyAsync(p => p.Id == id, ct);
            }).ConfigureAwait(false);

        Role role;
        if (request.Id is null)
        {
            role = new Role();
            db.Roles.Add(role);
        }
        else
        {
            var key = PhpInput.IntVal(request.Id);
            role = await Roles().Include(r => r.Translations).Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == key, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }

        foreach (var locale in Locales)
        {
            var name = PhpInput.Text(request.Input.Value(locale + ".name"));
            if (role.Translations.FirstOrDefault(t => t.Locale == locale) is { } translation)
            {
                translation.Name = name;
            }
            else
            {
                role.Translations.Add(new RoleTranslation { Locale = locale, Name = name });
            }
        }

        // attach / sync: S-031 decision 2 — a repeated id links once (the pivot has one row per pair).
        var ids = request.Input.Expand("permission_ids.*").Select(k => PhpInput.IntVal(request.Input.Value(k))).Distinct().ToList();
        role.Permissions.RemoveAll(rp => !ids.Contains(rp.PermissionId));
        role.Permissions.AddRange(ids.Where(id => role.Permissions.All(rp => rp.PermissionId != id)).Select(id => new RolePermission { PermissionId = id }));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<bool> Handle(DeleteRole request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var role = await RoleAsync(request.Id, cancellationToken).ConfigureAwait(false);
        var roleId = role.Id;
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.RoleId == roleId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        db.Roles.Remove(role);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<PermissionGroupPage> Handle(PermissionGroupPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var withPermissions = db.PermissionCategories.Where(c => db.Permissions.Any(p => p.PermissionCategoryId == c.Id));
        var total = await withPermissions.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var categories = await withPermissions.AsNoTracking().Include(c => c.Translations).OrderBy(c => c.Id)
            .Skip((request.Page - 1) * PermissionGroupPageQuery.PerPage).Take(PermissionGroupPageQuery.PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        var categoryIds = categories.Select(c => c.Id).ToList();
        var permissionIds = await db.Permissions.Where(p => categoryIds.Contains(p.PermissionCategoryId)).Select(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var permissions = await AccessViews.PermissionsAsync(db, permissionIds, cancellationToken).ConfigureAwait(false);
        return new PermissionGroupPage(categories.Select(c => new PermissionGroupView(c.Id, c.Key, c.Icon, c.CreatedAt, AccessViews.Names(c.Translations.Select(t => (t.Locale, t.Name))),
            permissions.Where(p => p.CategoryId == c.Id).ToList())).ToList(), total, PermissionGroupPageQuery.PerPage, request.Page);
    }

    public async ValueTask<IReadOnlyList<StaffPermissionView>> Handle(AllPermissions request, CancellationToken cancellationToken)
    {
        var ids = await db.Permissions.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Select(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var views = await AccessViews.PermissionsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        return ids.Select(id => views.First(v => v.Id == id)).ToList();
    }

    public async ValueTask<StaffPermissionView> Handle(FindPermissionRow request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = await PermissionAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return (await AccessViews.PermissionsAsync(db, [permission.Id], cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<bool> Handle(StorePermissions request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;

        // S-031 decision 3: the gate maps each route to one permission, so a back route name is unique (Laravel had no rule).
        // Q-05 (QC F307): a name is saved as the catalog key it stands for (Laravel-era names translated); one that names no
        // dashboard permission is refused (exists).
        var sent = input.Expand("back_route_names.*").Select(k => GateKey(input.Value(k))).ToList();
        await LaravelValidator.ValidateAsync(input,
        [
            new("permission_category_id", "required|exists"),
            new("back_route_names", "required|array"),
            new("back_route_names.*", "string|exists|unique"),
            new("front_route_names", "required|array"),
            new("front_route_names.*", "string"),
            new("titles", "required|array"),
            new("icons", "required|array"),
            new("show_in_side_bar", "required|array"),
        ], request.Locale, cancellationToken,
            exists: (attribute, value, _, ct) => attribute == "permission_category_id" ? CategoryExistsAsync(value, ct) : Task.FromResult(GateKey(value) is not null),
            unique: async (_, value, _, ct) => sent.Count(s => s == GateKey(value)) == 1
                && !await db.Permissions.AnyAsync(p => p.BackRouteName == GateKey(value), ct).ConfigureAwait(false)).ConfigureAwait(false);

        var categoryId = PhpInput.IntVal(input.Value("permission_category_id"));
        var count = input.Expand("front_route_names.*").Count;
        for (var i = 0; i < count; i++)
        {
            // Permission::create per entry, no transaction: an undefined index is a 500 after the earlier rows were saved.
            var permission = new Permission
            {
                FrontRouteName = PhpInput.Text(input.Value($"front_route_names.{i}")),
                BackRouteName = GateKey(Required(input, $"back_route_names.{i}"))!,
                Icon = Required(input, $"icons.{i}") is { } icon ? PhpInput.Text(icon) : null,
                IsControlPermission = Flag(Required(input, $"is_control_permissions.{i}")),
                PermissionCategoryId = categoryId,
                ShowInSideBar = Flag(Required(input, $"show_in_side_bar.{i}")),
            };
            Required(input, $"titles.{i}");

            // titles[i]['ar'|'en']: a scalar entry is ignored by the translatable fill (no translations).
            if (input.Value($"titles.{i}") is System.Collections.IDictionary)
            {
                foreach (var locale in Locales)
                {
                    if (Required(input, $"titles.{i}.{locale}") is System.Collections.IDictionary)
                    {
                        permission.Translations.Add(new PermissionTranslation { Locale = locale, Title = PhpInput.Text(input.Value($"titles.{i}.{locale}.title")) });
                    }
                }
            }

            db.Permissions.Add(permission);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    public async ValueTask<bool> Handle(UpdatePermissionRow request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = PhpInput.IntVal(request.Id);
        var permission = await db.Permissions.Include(p => p.Translations).FirstOrDefaultAsync(p => p.Id == key, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        await LaravelValidator.ValidateAsync(request.Input,
        [
            new("back_route_name", "required|string|exists|unique"),
            new("front_route_name", "required|string"),
            new("icon", "nullable"),
            new("show_in_side_bar", "required|in:0,1"),
            new("is_control_permission", "required|in:0,1"),
            new("ar.title", "required|string|between:3,250"),
            new("en.title", "required|string|between:3,250"),
        ], request.Locale, cancellationToken,
            exists: (_, value, _, _) => Task.FromResult(GateKey(value) is not null),
            unique: async (_, value, _, ct) => !await db.Permissions.AnyAsync(p => p.BackRouteName == GateKey(value) && p.Id != permission.Id, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        permission.BackRouteName = GateKey(request.Input.Value("back_route_name"))!;
        permission.FrontRouteName = PhpInput.Text(request.Input.Value("front_route_name"));
        if (request.Input.Has("icon"))
        {
            permission.Icon = request.Input.Value("icon") is { } icon ? PhpInput.Text(icon) : null;
        }

        permission.ShowInSideBar = Flag(request.Input.Value("show_in_side_bar"));
        permission.IsControlPermission = Flag(request.Input.Value("is_control_permission"));
        foreach (var locale in Locales)
        {
            var title = PhpInput.Text(request.Input.Value(locale + ".title"));
            if (permission.Translations.FirstOrDefault(t => t.Locale == locale) is { } translation)
            {
                translation.Title = title;
            }
            else
            {
                permission.Translations.Add(new PermissionTranslation { Locale = locale, Title = title });
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<bool> Handle(DeletePermissionRow request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = await PermissionAsync(request.Id, cancellationToken).ConfigureAwait(false);

        // permission_role rows go with the permission (Laravel's pivot cascades).
        await db.RolePermissions.Where(rp => rp.PermissionId == permission.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        db.Permissions.Remove(permission);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Roles as Laravel knew them: every role but the superadmin's.</summary>
    private IQueryable<Role> Roles() => db.Roles.Where(r => r.Slug == null || r.Slug != PermissionRules.SuperAdmin);

    private static IQueryable<Role> Latest(IQueryable<Role> roles) => roles.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);

    /// <summary>The catalog key a sent back route name stands for (Q-05, F307); null when it names no dashboard permission.</summary>
    private static string? GateKey(object? value) => PermissionNames.Resolve(PhpInput.Text(value), DashboardPermissionCatalog.Default);

    private async Task<Role> RoleAsync(string id, CancellationToken cancellationToken)
    {
        var key = PhpInput.IntVal(id);
        return await Roles().FirstOrDefaultAsync(r => r.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
    }

    private async Task<Permission> PermissionAsync(string id, CancellationToken cancellationToken)
    {
        var key = PhpInput.IntVal(id);
        return await db.Permissions.FirstOrDefaultAsync(p => p.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
    }

    private Task<bool> CategoryExistsAsync(object? value, CancellationToken cancellationToken)
    {
        var id = PhpInput.IntVal(value);
        return db.PermissionCategories.AnyAsync(c => c.Id == id, cancellationToken);
    }

    /// <summary>PHP's undefined array index: a 500.</summary>
    private static object? Required(IValidationData input, string path) =>
        input.Has(path) ? input.Value(path) : throw new InvalidOperationException("Undefined array key " + path);

    /// <summary>A tinyint written by the non-strict connection: the value as a number (null, '' and text store 0).</summary>
    private static bool Flag(object? value) => PhpInput.IntVal(value) != 0;
}

/// <summary>Role and permission views shared by the staff, role and permission routes.</summary>
public static class AccessViews
{
    public static async Task<IReadOnlyList<StaffPermissionView>> PermissionsAsync(IAppDb db, IReadOnlyCollection<long> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var permissions = await db.Permissions.AsNoTracking().Include(p => p.Translations).Where(p => ids.Contains(p.Id)).OrderBy(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var categoryIds = permissions.Select(p => p.PermissionCategoryId).Distinct().ToList();
        var categories = await db.PermissionCategories.AsNoTracking().Include(c => c.Translations).Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => Names(c.Translations.Select(t => (t.Locale, t.Name))), cancellationToken).ConfigureAwait(false);
        return permissions.Select(p => new StaffPermissionView(p.Id, p.FrontRouteName, p.BackRouteName, p.Icon, p.IsControlPermission, p.ShowInSideBar,
            p.PermissionCategoryId, Names(p.Translations.Select(t => (t.Locale, t.Title))), categories[p.PermissionCategoryId])).ToList();
    }

    public static async Task<IReadOnlyList<StaffRoleView>> RolesAsync(IAppDb db, IReadOnlyList<Role> roles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(roles);
        var roleIds = roles.Select(r => r.Id).ToList();
        var loaded = await db.Roles.AsNoTracking().Include(r => r.Translations).Include(r => r.Permissions).Where(r => roleIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, cancellationToken).ConfigureAwait(false);
        var views = await PermissionsAsync(db, loaded.Values.SelectMany(r => r.Permissions.Select(p => p.PermissionId)).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        return roles.Select(r => loaded[r.Id]).Select(r => new StaffRoleView(r.Id, Names(r.Translations.Select(t => (t.Locale, t.Name))),
            views.Where(v => r.Permissions.Any(rp => rp.PermissionId == v.Id)).ToList())).ToList();
    }

    public static Dictionary<string, string> Names(IEnumerable<(string Locale, string Name)> translations) =>
        translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal);
}
