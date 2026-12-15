using System.Globalization;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Errors;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Orders;

/// <summary>S-045: the provider's orders and status changes, and the dashboard provider's orders.</summary>
public static class ProviderOrderEndpoints
{
    public static IEndpointRouteBuilder MapProviderOrders(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        api.MapGet("/api/provider/orders", Index);
        api.MapGet("/api/provider/orders/{order}", Show);
        api.MapPost("/api/provider/change_status/{order_id}", ChangeStatus);

        // Decision 8: apiResource routes whose controller methods do not exist (Laravel's BadMethodCallException).
        api.MapPost("/api/provider/orders", Missing);
        api.MapMethods("/api/provider/orders/{order}", ["PUT", "PATCH", "DELETE"], (string order, HttpContext http, LaravelAuth auth) => Missing(http, auth));
        routes.MapDashboard().RequireLaravelAuth().MapGet("/api/dashboard/provider_orders/{id}", DashboardIndex);
        return routes;
    }

    private static async Task<IResult> Missing(HttpContext http, LaravelAuth auth)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        return LaravelErrors.ServerError();
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        // G-05 decision 3 (D16): the store portal asks for the oldest first (Laravel ordered by latest() only).
        var filter = ClientOrderEndpoints.Filter(http) with { OldestFirst = http.LaravelInput().GetString("sorted") == "old_to_new" };
        var page = await mediator.Send(new ListProviderOrders(user.Id, filter), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var body = Php.Obj(
            ("data", Php.List(page.Items.Select(o => (object?)ClientOrderEndpoints.Order(o.Order, root, locale.Value, disk, o)))),
            ("status", "success"),
            ("message", ""),
            ("available_status", ClientOrderEndpoints.AvailableStatus(locale.Value)));

        // Q-06 (QC F227): the store portal gets the total and last page Laravel never printed.
        return new PhpJsonResult(ClientOrderEndpoints.WithPages(body, page.Items.Count, page.Total, filter.Page, http, locale.Value, typo: false));
    }

    private static async Task<IResult> Show(string order, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new ShowProviderOrder(order, user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", ClientOrderEndpoints.Order(view.Order, ProviderProductEndpoints.Root(http), locale.Value, disk, view)), ("status", "success"),
            ("message", "")));
    }

    private static async Task<IResult> ChangeStatus(string order_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
        INotificationWriter notifications, IPushNotifier push)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new ChangeProviderOrderStatus(order_id, new LaravelValidationData(http.LaravelInput()), user.Id, locale.Value), http.RequestAborted);
        if (outcome.View is not { } view)
        {
            // G-05 decision 2 (D15) gave the reason; G-08 decision 1 answers 422 now that no app reads the 200 (Flutter never calls this route).
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", LaravelTranslator.Default.Get(outcome.Message!, locale.Value))),
                StatusCodes.Status422UnprocessableEntity);
        }

        var root = ProviderProductEndpoints.Root(http);
        var store = await mediator.Send(new StoreNameOf(user.Id), http.RequestAborted);
        await NotifyAsync(view.Order.Order, user, store, outcome.Client!, root, disk, notifications, push, http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", ClientOrderEndpoints.Order(view.Order, root, locale.Value, disk, view)),
            ("message", LaravelTranslator.Default.Get(outcome.Message!, locale.Value))));
    }

    private static async Task<IResult> DashboardIndex(string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var page = await mediator.Send(new DashboardProviderOrders(id, ClientOrderEndpoints.Filter(http), staff.Id), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Orders.Select(v => (object?)ClientOrderEndpoints.Order(v.Order, root, locale.Value, disk, v)).ToList(), page.Total, OrderFilter.PerPage, page.Page,
            PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""), ("profit", (double)page.Profit))));
    }

    /// <summary>
    /// The client's database <c>Order\Provider\ChangeOrderStatusNotification</c> and its push in the client's locale. Q-06
    /// (E-45a): the text names the store (Laravel read store_name off the user and printed nothing).
    /// </summary>
    private static async Task NotifyAsync(Order order, User provider, string store, User client, string root, IPublicDisk disk, INotificationWriter notifications,
        IPushNotifier push, CancellationToken cancellationToken)
    {
        string Text(string part, string locale) => LaravelTranslator.Default.Get($"dashboard.provider.order.notifications.{part}.{order.Status}", locale,
            new Dictionary<string, string> { ["order_id"] = order.Id.ToString(CultureInfo.InvariantCulture), ["provider_name"] = store });
        PhpMap Both(string part) => Php.Obj(("ar", Text(part, "ar")), ("en", Text(part, "en")));
        var data = Php.Obj(("sender_data", Php.Obj(("id", provider.Id), ("full_name", provider.FullName), ("avatar", ClientOrderEndpoints.Avatar(provider, root, disk)))),
            ("title", Both("title")), ("body", Both("body")), ("notify_type", "provider"), ("notify_status", order.Status), ("notify_id", order.Id));
        await notifications.WriteAsync(@"App\Notifications\Order\Provider\ChangeOrderStatusNotification", (ulong)client.Id, PhpJson.Serialize(data), cancellationToken);
        await push.PushAsync(Text("title", client.Locale), Text("body", client.Locale), [(ulong)client.Id], PushData.Of("provider", order.Status, order.Id), cancellationToken);
    }
}
