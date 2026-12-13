using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.ColorsSizes;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Countries;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Categories;

/// <summary>S-022: dashboard, client and provider category controllers with Laravel's URIs and resources.</summary>
public static class CategoryEndpoints
{
    private const string DefaultImage = "dashboardAssets/images/banner/banner-2.jpg";

    public static IEndpointRouteBuilder MapCategories(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/category", Index);
        dashboard.MapPost("/api/dashboard/category", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(null, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/category/{category}", Show);
        dashboard.MapMethods("/api/dashboard/category/{category}", ["PUT", "PATCH"], (string category, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(Id(category), http, mediator, locale, disk));
        dashboard.MapDelete("/api/dashboard/category/{category}", Destroy);
        dashboard.MapGet("/api/dashboard/get_all_main_category", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => List(CategoryList.DashboardMain, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/get_all_category", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => List(CategoryList.All, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/category_tree", Tree);
        dashboard.MapGet("/api/dashboard/get_categories_features", Features);
        dashboard.MapGet("/api/dashboard/category/{id}/get_root", GetRoot);

        var api = routes.MapLaravelApi();
        api.MapGet("/api/client/main_category", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => List(CategoryList.ClientMain, http, mediator, locale, disk));
        api.MapGet("/api/client/provider_categories/{provider_id}", ProviderStore);
        api.MapGet("/api/provider/categories/{category_id?}", Browse);
        api.MapGet("/api/provider/provider/categories", ProviderAvailable);
        api.MapGet("/api/provider/provider/categories/{category_id}", ProviderSub);
        api.MapGet("/api/provider/provider_clients", ProviderClients);
        return routes;
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new DashboardCategoryPage(input.GetString("category_id"), input.GetString("keyword"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        var root = Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(n => (object?)Simple(page.Catalog, n, locale.Value, root, disk)).ToList(), page.Total, page.PerPage, page.Page,
            PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", null))));
    }

    private static async Task<IResult> List(CategoryList kind, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var selection = await mediator.Send(new ListCategories(kind), http.RequestAborted);
        var root = Root(http);
        return kind switch
        {
            CategoryList.DashboardMain => Collection(selection.Items.Select(n => Simple(selection.Catalog, n, locale.Value, root, disk)), null),
            CategoryList.ClientMain => Collection(selection.Items.Select(n => App(selection.Catalog, n, locale.Value, root, disk, null)), null),
            _ => Collection(selection.Items.Select(n => Full(selection.Catalog, n, locale.Value, root, disk)), ""),
        };
    }

    private static async Task<IResult> Show(string category, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var selection = await mediator.Send(new FindCategory(Id(category)), http.RequestAborted);
        return Single(Full(selection.Catalog, selection.Items[0], locale.Value, Root(http), disk), "");
    }

    private static async Task<IResult> GetRoot(string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var selection = await mediator.Send(new FindCategory(Id(id), Root: true), http.RequestAborted);
        return Single(Simple(selection.Catalog, selection.Items[0], locale.Value, Root(http), disk), "");
    }

    /// <summary><c>category_tree</c> (dashboard and provider): active roots as CategoryWithAllChildrenResource.</summary>
    internal static async Task<IResult> Tree(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var selection = await mediator.Send(new ListCategories(CategoryList.Tree), http.RequestAborted);
        PhpMap Node(CategoryNode node)
        {
            var text = node.Text(locale.Value);
            var map = Php.Obj(("id", node.Id), ("have_size", node.HaveSize), ("have_color", node.HaveColor),
                ("label", CountryResources.Nullable(text.Name)), ("slug", CountryResources.Nullable(text.Slug)));
            var children = selection.Catalog.Children(node);
            if (children.Count > 0)
            {
                map.Set("children", Php.List(children.Select(c => (object?)Node(c))));
            }

            return map;
        }

        return Collection(selection.Items.Select(Node), "");
    }

    private static async Task<IResult> Features(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var ids = http.LaravelInput().GetList("category_ids").Select(v => long.TryParse(v, out var id) ? id : -1).ToList();
        var bundle = await mediator.Send(new CategoriesFeatures(ids), http.RequestAborted);
        var root = Root(http);
        var code = locale.Value;
        IEnumerable<object?> CategoriesOf(IEnumerable<long> categoryIds) =>
            categoryIds.Select(bundle.Catalog.Find).OfType<CategoryNode>().Select(n => (object?)Simple(bundle.Catalog, n, code, root, disk));
        return new PhpJsonResult(Php.Obj(
            ("status", "success"),
            ("data", Php.Obj(
                ("colors", Php.List(bundle.Colors.Select(c => (object?)ColorSizeResources.SimpleColor(c, code, root, disk)))),
                ("sizes", Php.List(bundle.Sizes.Select(s => (object?)ColorSizeResources.SimpleSize(bundle.Catalog, s, code, root, disk)))),
                ("features", Php.List(bundle.Features.Select(f =>
                {
                    var feature = Php.Obj(
                        ("id", f.Id), ("name", CountryResources.Nullable(f.Names.GetValueOrDefault(code))), ("is_active", true), ("ordering", 0L),
                        ("categories", Php.List(CategoriesOf(f.CategoryIds))),
                        ("values", Php.List(f.Values.Select(v =>
                        {
                            var value = Php.Obj(("id", v.Id), ("value", CountryResources.Nullable(v.Names.GetValueOrDefault(code))));
                            foreach (var l in CountryCommandHandlers.Locales)
                            {
                                value.Set(l, Php.Obj(("value", CountryResources.Nullable(v.Names.GetValueOrDefault(l)))));
                            }

                            return (object?)value;
                        }))));
                    foreach (var l in CountryCommandHandlers.Locales)
                    {
                        feature.Set(l, Php.Obj(("name", CountryResources.Nullable(f.Names.GetValueOrDefault(l)))));
                    }

                    return (object?)feature;
                }))))),
            ("message", "")));
    }

    private static async Task<IResult> ProviderStore(string provider_id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var selection = await mediator.Send(new ProviderStoreCategories(Id(provider_id)), http.RequestAborted);
        return Collection(selection.Items.Select(n => App(selection.Catalog, n, locale.Value, Root(http), disk, null)), null);
    }

    /// <summary>
    /// Provider <c>categories/{category_id?}</c>: with a token, the user's main categories with its sub-categories
    /// (ProviderCategoryResource); as a guest, active roots with children or the children of <c>category_id</c>. G-05
    /// decision 1 (D14): with a token, a sent <c>page</c> opts in to Laravel's paginated shape (15 main categories a page).
    /// </summary>
    private static async Task<IResult> Browse(string? category_id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var root = Root(http);
        if (await auth.UserAsync(http.RequestAborted) is { } user)
        {
            var links = await mediator.Send(new ProviderLinks(user.Id), http.RequestAborted);
            PhpMap Item(CategoryNode main) => App(links.Catalog, main, locale.Value, root, disk, links.Subs);
            var input = http.LaravelInput();
            if (!input.Has("page"))
            {
                return Collection(links.Mains.Select(Item), null);
            }

            const int perPage = DashboardCategoryPage.PerPage;
            var page = LaravelPaginator.CurrentPage(input.Get("page"));
            return new PhpJsonResult(LaravelPaginator.ResourceCollection(
                links.Mains.Skip((page - 1) * perPage).Take(perPage).Select(m => (object?)Item(m)).ToList(), links.Mains.Count, perPage, page,
                PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", null))));
        }

        var selection = await mediator.Send(new BrowseCategories(category_id), http.RequestAborted);
        return Collection(selection.Items.Select(n => App(selection.Catalog, n, locale.Value, root, disk, null)), "");
    }

    private static async Task<IResult> ProviderAvailable(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var links = await mediator.Send(new ProviderLinks(user.Id), http.RequestAborted);
        return Collection(links.Mains.Select(m => App(links.Catalog, m, locale.Value, Root(http), disk, links.Subs)), "");
    }

    private static async Task<IResult> ProviderSub(string category_id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var links = await mediator.Send(new ProviderLinks(user.Id), http.RequestAborted);
        var parent = Id(category_id);
        var subs = links.Subs.Select(links.Catalog.Find).OfType<CategoryNode>().Where(n => n.ParentId == parent).OrderBy(n => n.Ordering).ThenBy(n => n.Id);
        return Collection(subs.Select(n => App(links.Catalog, n, locale.Value, Root(http), disk, null)), "");
    }

    private static async Task<IResult> ProviderClients(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.UserAsync(http.RequestAborted);
        var clients = await mediator.Send(new ProviderClients(user?.Id), http.RequestAborted);
        var root = Root(http);
        return Collection(clients.Select(c => SimpleUser(c, locale.Value, root, disk)), "");
    }

    /// <summary><c>Dashboard/Client/SimpleClientResource</c> (≡ <c>Dashboard/Provider/SimpleProviderResource</c>).</summary>
    internal static PhpMap SimpleUser(ClientView c, string locale, string root, IPublicDisk disk)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(disk);
        return Php.Obj(
            ("id", c.Id),
            ("full_name", c.FullName),
            ("email", CountryResources.Nullable(c.Email)),
            ("phone_code", CountryResources.Nullable(c.PhoneCode)),
            ("phone", CountryResources.Nullable(c.Phone)),
            ("avatar", c.AvatarFile is { } avatar ? disk.Url("images/user/" + avatar, root) : root + "/dashboardAssets/images/backgrounds/avatar.jpg"),
            ("number_of_orders", (long)c.NumberOfOrders),
            ("user_type", c.AccountType),
            ("is_active", c.IsActive),
            ("country", c.Country is { } country ? CountryResources.Simple(country, locale, root, disk) : null));
    }

    private static async Task<IResult> Save(long? id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var result = await mediator.Send(new SaveCategory(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        if (result.Saved is not { } saved)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", LaravelTranslator.Default.Get(result.FailureMessageKey!, locale.Value))), StatusCodes.Status422UnprocessableEntity);
        }

        return Single(Full(saved.Catalog, saved.Items[0], locale.Value, Root(http), disk),
            LaravelTranslator.Default.Get(id is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", locale.Value), created: id is null);
    }

    /// <summary>Q-03 (QC F412): a category in use is refused with the dashboard's in-use answer (422, as FE-3/4/5).</summary>
    private static async Task<IResult> Destroy(string category, HttpContext http, IMediator mediator, RequestLocale locale) =>
        await mediator.Send(new DestroyCategory(Id(category)), http.RequestAborted)
            ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))))
            : new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.category_in_use", locale.Value))),
                StatusCodes.Status422UnprocessableEntity);

    /// <summary>SimpleCategoryResource (recursive <c>parent</c>; <c>tag</c> is not a translated attribute, so always null).</summary>
    internal static PhpMap Simple(CategoryCatalog catalog, CategoryNode node, string locale, string root, IPublicDisk disk)
    {
        var text = node.Text(locale);
        return Php.Obj(
            ("id", node.Id), ("is_active", node.IsActive), ("provider_add_product", node.ProviderAddProduct), ("have_size", node.HaveSize), ("have_color", node.HaveColor),
            ("parent", catalog.Parent(node) is { } parent ? Simple(catalog, parent, locale, root, disk) : null),
            ("ordering", node.Ordering == 0 ? null : (long)node.Ordering),
            ("label", CountryResources.Nullable(text.Name)), ("slug", CountryResources.Nullable(text.Slug)), ("desc", CountryResources.Nullable(text.Desc)), ("tag", null),
            ("image", Image(node, root, disk)),
            ("count_of_children", (long)catalog.CountOfChildren(node)),
            ("count_of_products", (long)catalog.CountOfProducts(node)));
    }

    /// <summary>CategoryResource: products counted over the leaf descendants, then <c>{label, desc, slug, tag}</c> per locale.</summary>
    private static PhpMap Full(CategoryCatalog catalog, CategoryNode node, string locale, string root, IPublicDisk disk)
    {
        var map = Php.Obj(
            ("id", node.Id), ("is_active", node.IsActive), ("provider_add_product", node.ProviderAddProduct), ("have_size", node.HaveSize), ("have_color", node.HaveColor),
            ("parent", catalog.Parent(node) is { } parent ? Simple(catalog, parent, locale, root, disk) : null),
            ("ordering", node.Ordering == 0 ? null : (long)node.Ordering),
            ("image", Image(node, root, disk)),
            ("count_of_children", (long)catalog.CountOfChildren(node)),
            ("count_of_products", (long)catalog.CountOfLeafProducts(node)));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var text = node.Text(code);
            map.Set(code, Php.Obj(("label", CountryResources.Nullable(text.Name)), ("desc", CountryResources.Nullable(text.Desc)),
                ("slug", CountryResources.Nullable(text.Slug)), ("tag", CountryResources.Nullable(text.Tag))));
        }

        return map;
    }

    /// <summary>
    /// The apps' CategoryResource: <c>sub_categories</c> are the children (recursively); with <paramref name="only"/>, the
    /// first level keeps only those sub-categories (the provider's), deeper levels are complete.
    /// </summary>
    internal static PhpMap App(CategoryCatalog catalog, CategoryNode node, string locale, string root, IPublicDisk disk, IReadOnlySet<long>? only)
    {
        var children = catalog.Children(node).Where(c => only is null || only.Contains(c.Id));
        var map = Php.Obj(
            ("id", node.Id),
            ("name", CountryResources.Nullable(node.Text(locale).Name)),
            ("image", Image(node, root, disk)),
            ("sub_categories", Php.List(children.Select(c => (object?)App(catalog, c, locale, root, disk, null)))));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            map.Set("name_" + code, CountryResources.Nullable(node.Text(code).Name));
        }

        return map;
    }

    internal static string Image(CategoryNode node, string root, IPublicDisk disk) =>
        node.ImageFile is { } file ? disk.Url("images/categories/" + file, root) : root + "/" + DefaultImage;

    private static long Id(string? value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    private static PhpJsonResult Collection(IEnumerable<PhpMap> items, string? message) =>
        new(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", message)));

    /// <summary>A resource response; <paramref name="created"/> = Laravel's 201 for a model created in this request.</summary>
    private static PhpJsonResult Single(PhpMap item, string message, bool created = false) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)), created ? StatusCodes.Status201Created : StatusCodes.Status200OK);

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
