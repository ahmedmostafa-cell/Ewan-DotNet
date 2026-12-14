using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.People;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Mediator;

namespace Ewan.API.Endpoints.People;

/// <summary>
/// S-033: the dashboard client routes and the provider list/delete routes with Laravel's URIs, resources and envelopes
/// (lists: <c>status</c> before <c>message</c>; deletes answer <c>messages</c>).
/// </summary>
public static class DashboardPeopleEndpoints
{
    public static IEndpointRouteBuilder MapDashboardPeople(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/client", ClientIndex);
        dashboard.MapPost("/api/dashboard/client", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            SaveClient(null, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/clients_without_pagination", ClientsWithoutPagination);
        dashboard.MapGet("/api/dashboard/client/{client}", ClientShow);
        dashboard.MapMethods("/api/dashboard/client/{client}", ["PUT", "PATCH"], (string client, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            SaveClient(client, http, mediator, locale, disk));
        dashboard.MapDelete("/api/dashboard/client/{client}", async (string client, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DeleteClient(client), http.RequestAborted);
            return Deleted(locale);
        });
        dashboard.MapPost("/api/dashboard/client/{client}/ban", async (string client, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            Single(Client(await mediator.Send(new BanClient(client, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted), http, locale, disk),
                LaravelTranslator.Default.Get("dashboard.messages.client_banned", locale.Value)));
        dashboard.MapPost("/api/dashboard/client/{client}/unban", async (string client, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            Single(Client(await mediator.Send(new UnbanClient(client), http.RequestAborted), http, locale, disk),
                LaravelTranslator.Default.Get("dashboard.messages.client_unbanned", locale.Value)));

        dashboard.MapGet("/api/dashboard/provider", ProviderIndex);
        dashboard.MapGet("/api/dashboard/providers_without_pagination", ProvidersWithoutPagination);
        dashboard.MapDelete("/api/dashboard/provider/{provider}", async (string provider, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DeleteProvider(provider), http.RequestAborted);
            return Deleted(locale);
        });
        dashboard.MapPost("/api/dashboard/delete_provider_category", async (HttpContext http, IMediator mediator, RequestLocale locale) =>
            await mediator.Send(new DeleteProviderCategory(new LaravelValidationData(http.LaravelInput())), http.RequestAborted)
                ? Deleted(locale)
                : Failed(locale));
        return routes;
    }

    private static async Task<IResult> ClientIndex(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Page(await mediator.Send(new ClientPageQuery(Filter(http)), http.RequestAborted), http, locale, disk, withBan: true);

    private static async Task<IResult> ProviderIndex(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Page(await mediator.Send(new ProviderPageQuery(Filter(http)), http.RequestAborted), http, locale, disk);

    private static async Task<IResult> ClientsWithoutPagination(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        List(await mediator.Send(new AllClients(), http.RequestAborted), http, locale, disk, withBan: true);

    private static async Task<IResult> ProvidersWithoutPagination(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        List(await mediator.Send(new AllProviders(), http.RequestAborted), http, locale, disk);

    private static async Task<IResult> ClientShow(string client, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Single(Client(await mediator.Send(new FindClient(client), http.RequestAborted), http, locale, disk), "");

    private static async Task<IResult> SaveClient(string? client, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveClient(client, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return saved is null
            ? Failed(locale)
            : Single(Client(saved, http, locale, disk), LaravelTranslator.Default.Get(client is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", locale.Value));
    }

    /// <summary><c>Dashboard\Client\ClientResource</c>.</summary>
    private static PhpMap Client(ClientDetail detail, HttpContext http, RequestLocale locale, IPublicDisk disk)
    {
        var c = detail.View;
        var root = Root(http);
        return Php.Obj(
            ("id", c.Id),
            ("full_name", c.FullName),
            ("email", CountryResources.Nullable(c.Email)),
            ("phone_code", CountryResources.Nullable(c.PhoneCode)),
            ("phone", CountryResources.Nullable(c.Phone)),
            ("avatar", c.AvatarFile is { } avatar ? disk.Url("images/user/" + avatar, root) : root + "/dashboardAssets/images/backgrounds/avatar.jpg"),
            ("is_active", c.IsActive),
            ("country", c.Country is { } country ? CountryResources.Simple(country, locale.Value, root, disk) : null),
            ("lat", detail.Lat),
            ("lng", detail.Lng),
            ("location_description", detail.LocationDescription),
            ("is_ban", c.IsBanned),
            ("ban_reason", c.BanReason));
    }

    /// <summary>
    /// The list item: <c>SimpleClientResource</c>, plus the ban state on the client lists only (G-06, B9). The resource is
    /// shared with orders, products and withdrawals, whose answers stay as they are.
    /// </summary>
    private static PhpMap Item(ClientView user, string locale, string root, IPublicDisk disk, bool withBan)
    {
        var item = CategoryEndpoints.SimpleUser(user, locale, root, disk);
        if (withBan)
        {
            item.Set("is_ban", user.IsBanned);
            item.Set("ban_reason", user.BanReason);
        }

        return item;
    }

    private static PeopleFilter Filter(HttpContext http)
    {
        var input = http.LaravelInput();
        string? Text(string key) => input.Get(key) is { } value ? PhpInput.Text(value) : null;
        return new PeopleFilter(Text("keyword"), Text("country_id"), Text("city_id"), Text("start_date"), Text("end_date"), Text("status"),
            LaravelPaginator.CurrentPage(input.Get("page")));
    }

    private static PhpJsonResult Page(PeoplePage page, HttpContext http, RequestLocale locale, IPublicDisk disk, bool withBan = false)
    {
        var root = Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(u => (object?)Item(u, locale.Value, root, disk, withBan)).ToList(),
            page.Total, PeopleFilter.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static PhpJsonResult List(IReadOnlyList<ClientView> users, HttpContext http, RequestLocale locale, IPublicDisk disk, bool withBan = false)
    {
        var root = Root(http);
        return new PhpJsonResult(Php.Obj(("data", Php.List(users.Select(u => Item(u, locale.Value, root, disk, withBan)))), ("status", "success"), ("message", "")));
    }

    private static PhpJsonResult Single(PhpMap data, string message) => new(Php.Obj(("data", data), ("status", "success"), ("message", message)));

    private static PhpJsonResult Deleted(RequestLocale locale) =>
        new(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))));

    private static PhpJsonResult Failed(RequestLocale locale) =>
        new(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale.Value))),
            StatusCodes.Status422UnprocessableEntity);

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
