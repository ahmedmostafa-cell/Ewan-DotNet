using System.Globalization;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Errors;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Auth;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Orders;

/// <summary>S-047: the client's return request, the provider's returns and decisions, the dashboard's returns.</summary>
public static class ReturnEndpoints
{
    public static IEndpointRouteBuilder MapReturns(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        api.MapPost("/api/client/return_orders", Store);
        api.MapGet("/api/provider/return_orders", ProviderIndex);
        api.MapPost("/api/provider/change_return_status/{item_id}", ChangeStatus);

        // Decision 5: routes whose controller methods do not exist (Laravel's BadMethodCallException).
        api.MapGet("/api/provider/return_orders/{id}", (string id, HttpContext http, LaravelAuth auth) => Missing(http, auth));
        api.MapPost("/api/provider/delete_return_order/{id}", (string id, HttpContext http, LaravelAuth auth) => Missing(http, auth));

        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/return_orders", DashboardIndex);
        dashboard.MapGet("/api/dashboard/return_orders/{return_order}", DashboardShow);
        return routes;
    }

    private static async Task<IResult> Missing(HttpContext http, LaravelAuth auth)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        return LaravelErrors.ServerError();
    }

    private static async Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk, INotificationWriter notifications,
        IPushNotifier push)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new StoreReturn(new LaravelValidationData(http.LaravelInput()), user.Id, locale.Value), http.RequestAborted);
        if (outcome.View is not { } view)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", LaravelTranslator.Default.Get(outcome.Refusal!, locale.Value))),
                StatusCodes.Status422UnprocessableEntity);
        }

        var root = ProviderProductEndpoints.Root(http);
        await ClientOrderEndpoints.NotifyProviderAsync("return_order", view.Order, user, outcome.ProviderLocale, root, disk, notifications, push, http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", ClientOrderEndpoints.Order(view, root, locale.Value, disk)), ("status", "success"),
            ("message", LaravelTranslator.Default.Get("api.messages.send_successfully", locale.Value))));
    }

    private static async Task<IResult> ProviderIndex(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var returns = await mediator.Send(new ListProviderReturns(user.Id), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var data = new List<object?>();
        foreach (var r in returns)
        {
            data.Add(await ReturnAsync(r, root, http, mediator, locale, disk));
        }

        return new PhpJsonResult(Php.Obj(("data", Php.List(data)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> ChangeStatus(string item_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
        INotificationWriter notifications, IPushNotifier push)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var decision = await mediator.Send(new ChangeReturnStatus(item_id, new LaravelValidationData(http.LaravelInput()), user.Id, locale.Value), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var verb = decision.Line.Item.Status == "accepted" ? "accept_return" : "reject_return";
        var store = await mediator.Send(new StoreNameOf(user.Id), http.RequestAborted);
        await NotifyClientAsync(verb, decision, user, store, root, disk, notifications, push, http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", ClientOrderEndpoints.ReturnLine(decision.Line, decision.Order, root, locale.Value, disk, false)),
            ("message", LaravelTranslator.Default.Get("dashboard.provider.order." + verb, locale.Value))));
    }

    private static async Task<IResult> DashboardIndex(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var page = await mediator.Send(new ListDashboardReturns(ClientOrderEndpoints.Filter(http), staff.Id), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var data = new List<object?>();
        foreach (var r in page.Returns)
        {
            data.Add(await ReturnAsync(r, root, http, mediator, locale, disk));
        }

        return new PhpJsonResult(LaravelPaginator.ResourceCollection(data, page.Total,
            OrderFilter.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> DashboardShow(string return_order, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new ShowDashboardReturn(return_order, staff.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", await ReturnAsync(view, ProviderProductEndpoints.Root(http), http, mediator, locale, disk)), ("status", "success"),
            ("message", "")));
    }

    /// <summary>
    /// Provider <c>ReturnOrderResource</c> (the dashboard's too): the order as the provider prints it, its client as the client
    /// <c>SimpleUserResource</c> (null once deleted, where Laravel fails, decision 7), and the request's images keyed from 1 (<c>[]</c> when none).
    /// </summary>
    private static async Task<PhpMap> ReturnAsync(ReturnView returned, string root, HttpContext http, IMediator mediator, RequestLocale requestLocale, IPublicDisk disk)
    {
        var (view, locale) = (returned.Order, requestLocale.Value);
        var request = view.Order.Return!;
        var images = Php.Obj();
        var key = 0;
        foreach (var image in request.Images)
        {
            var url = disk.Url("images/return_orders/" + image.File, root);
            images.Set((++key).ToString(CultureInfo.InvariantCulture), Php.Obj(("id", image.Id), ("image", image.File), ("url", url)));
        }

        return Php.Obj(
            ("id", request.Return.Id),
            ("order", ClientOrderEndpoints.Order(view.Order, root, locale, disk, view)),
            ("user", returned.Client is { } client ? await ClientAuthEndpoints.SimpleUser(client, null, http, mediator, requestLocale, disk) : null),
            ("emoji", request.Return.Emoji?.ToString(CultureInfo.InvariantCulture) ?? ""),
            ("text", request.Return.Reason ?? ""),
            ("total_returned_price", (double)request.Total),
            ("return_order_items", Php.List(request.Lines.Select(l => (object?)ClientOrderEndpoints.ReturnLine(l, view.Order, root, locale, disk, false)))),
            ("images", key == 0 ? Php.List([]) : images),
            ("created_at", CountryResources.Date(request.Return.CreatedAt)));
    }

    /// <summary>
    /// <c>ChangeReturnOrderStatusNotification</c> to the client: the return's id as <c>order_id</c>, the store's name as
    /// <c>provider_name</c> (Q-06, E-45a; Laravel printed nothing), <c>notify_status</c> the line's new status and <c>notify_id</c> the
    /// line; the push in the client's locale.
    /// </summary>
    private static async Task NotifyClientAsync(string verb, ReturnDecision decision, User provider, string store, string root, IPublicDisk disk,
        INotificationWriter notifications, IPushNotifier push, CancellationToken cancellationToken)
    {
        var item = decision.Line.Item;
        string Text(string part, string locale) => LaravelTranslator.Default.Get($"dashboard.provider.order.notifications.{part}.{verb}", locale,
            new Dictionary<string, string> { ["order_id"] = item.ReturnId.ToString(CultureInfo.InvariantCulture), ["provider_name"] = store });
        PhpMap Both(string part) => Php.Obj(("ar", Text(part, "ar")), ("en", Text(part, "en")));
        var data = Php.Obj(("sender_data", Php.Obj(("id", provider.Id), ("full_name", provider.FullName), ("avatar", ClientOrderEndpoints.Avatar(provider, root, disk)))),
            ("title", Both("title")), ("body", Both("body")), ("notify_type", "provider"), ("notify_status", item.Status), ("notify_id", item.Id));
        var client = decision.Client;
        await notifications.WriteAsync(@"App\Notifications\Order\Provider\ChangeReturnOrderStatusNotification", (ulong)client.Id, PhpJson.Serialize(data), cancellationToken);
        await push.PushAsync(Text("title", client.Locale), Text("body", client.Locale), [(ulong)client.Id], PushData.Of("provider", item.Status, item.Id), cancellationToken);
    }
}
