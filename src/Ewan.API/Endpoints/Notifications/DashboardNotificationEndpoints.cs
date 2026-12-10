using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Orders;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Notifications;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Notifications;

/// <summary>S-052: the dashboard's notifications (own list and unread count, broadcast, staff notifications show / read / delete).</summary>
public static class DashboardNotificationEndpoints
{
    public static IEndpointRouteBuilder MapDashboardNotifications(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/unread-notification-count", UnreadCount);
        dashboard.MapPost("/api/dashboard/{notification}/read_notification", Read);
        dashboard.MapGet("/api/dashboard/notifications", Index);
        dashboard.MapPost("/api/dashboard/notifications", Broadcast);
        dashboard.MapGet("/api/dashboard/notifications/{notification}", Show);
        dashboard.MapDelete("/api/dashboard/notifications/{notification}", Destroy);
        return routes;
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, TimeProvider clock)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var input = http.LaravelInput();
        var type = input.Get("type") is { } value ? PhpInput.Text(value) : null;
        var page = await mediator.Send(new ListStaffNotifications(user.Id, type, LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        var data = page.Items.Select(n => (object?)NotificationEndpoints.Resource(n, locale.Value, clock, dashboard: true)).ToList();

        // Laravel's unread_count counts the unread notifications of the page, not of the user.
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(data, page.Total, NotificationHandlers.PerPage, page.Page, PageUrl.Of(http),
            locale.Value, Php.Obj(("status", "success"), ("message", ""), ("unread_count", (long)page.Items.Count(n => n.ReadAt is null)))));
    }

    private static async Task<IResult> UnreadCount(HttpContext http, IMediator mediator, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var count = await mediator.Send(new CountStaffUnread(user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", Php.Obj(("unread", (long)count))), ("messages", "")));
    }

    private static async Task<IResult> Broadcast(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
        INotificationWriter notifications, IPushNotifier push)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var picked = await mediator.Send(new PickBroadcastRecipients(new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);

        // ManagementNotification to each recipient (the same text in both languages), then one push.
        var data = PhpJson.Serialize(Php.Obj(
            ("sender_data", ClientOrderEndpoints.StaffSender(staff, ProviderProductEndpoints.Root(http), disk)),
            ("notify_type", "management"),
            ("title", Php.Obj(("en", picked.Title), ("ar", picked.Title))),
            ("body", Php.Obj(("en", picked.Body), ("ar", picked.Body)))));
        foreach (var userId in picked.UserIds)
        {
            await notifications.WriteAsync(@"App\Notifications\ManagementNotification", (ulong)userId, data, http.RequestAborted);
        }

        await push.PushAsync(picked.Title, picked.Body, picked.UserIds.Select(id => (ulong)id).ToList(), PushData.Of("management"), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.send_successfully", locale.Value))));
    }

    private static async Task<IResult> Show(string notification, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, TimeProvider clock)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var shown = await mediator.Send(new TouchStaffNotification(notification, user.Id, Delete: false), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", NotificationEndpoints.Resource(shown, locale.Value, clock, dashboard: true)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Read(string notification, HttpContext http, IMediator mediator, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new TouchStaffNotification(notification, user.Id, Delete: false), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", "")));
    }

    private static async Task<IResult> Destroy(string notification, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new TouchStaffNotification(notification, user.Id, Delete: true), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.delete_successfully", locale.Value))));
    }
}
