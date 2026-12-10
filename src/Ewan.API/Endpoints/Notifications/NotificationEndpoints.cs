using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Notifications;
using Ewan.Application.Localization;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Notifications;

/// <summary>S-051: the client's and the provider's notifications (list marks all read, unread count, show, delete, delete all).</summary>
public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotifications(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();

        // Declared before the resource routes, as Laravel, so the literal segment wins over {notification}.
        api.MapGet("/api/client/notifications/unread_notifications_count", UnreadCount);
        foreach (var side in new[] { "client", "provider" })
        {
            api.MapDelete($"/api/{side}/delete_all_notifications", DeleteAll);
            api.MapGet($"/api/{side}/notifications", Index);
            api.MapGet($"/api/{side}/notifications/{{notification}}", Show);
            api.MapDelete($"/api/{side}/notifications/{{notification}}", Destroy);
        }

        return routes;
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, TimeProvider clock)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var page = await mediator.Send(new ListNotifications(user.Id, LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"))), http.RequestAborted);
        var data = page.Items.Select(n => (object?)Resource(n, locale.Value, clock)).ToList();
        var body = LaravelPaginator.ResourceCollection(data, page.Total, NotificationHandlers.PerPage, page.Page, PageUrl.Of(http),
            locale.Value, Php.Obj(("status", "success"), ("message", "")));

        // Q-06 (QC F108): the client app reads the first page's next link from `linkss` (sic).
        body.TryGet("links", out var links);
        body.Set("linkss", links);
        return new PhpJsonResult(body);
    }

    private static async Task<IResult> UnreadCount(HttpContext http, IMediator mediator, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var count = await mediator.Send(new CountUnreadNotifications(user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Php.Obj(("count", (long)count))), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Show(string notification, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, TimeProvider clock)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var shown = await mediator.Send(new ShowNotification(user.Id, notification), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Resource(shown, locale.Value, clock)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Destroy(string notification, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new DeleteNotification(user.Id, notification), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", null), ("status", "success"), ("message", Deleted(locale))));
    }

    private static async Task<IResult> DeleteAll(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new DeleteAllNotifications(user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("message", Deleted(locale)), ("data", null)));
    }

    /// <summary>
    /// Client / provider <c>NotificationResource</c> (with <paramref name="dashboard"/>, the dashboard's: <c>sender_data</c> decoded instead of <c>order_id</c>): <c>id</c> (UUID), <c>created_time</c>, <c>created_at</c> (d/m/Y), <c>read_at</c>, <c>is_readed</c>,
    /// then the stored data (keys already printed win). When the data holds localised <c>title</c> and <c>body</c>, they become the request
    /// locale's text (a missing locale fails, as PHP's undefined key) and <c>order_id</c> is <c>notify_id</c> when truthy, else null.
    /// </summary>
    internal static PhpMap Resource(Notification n, string locale, TimeProvider clock, bool dashboard = false)
    {
        ArgumentNullException.ThrowIfNull(n);
        ArgumentNullException.ThrowIfNull(clock);
        // PHP: the array cast of the data column; anything but an array fails (`+` on null), as here.
        var data = (PhpMap)RequestInputReader.JsonColumn(n.Data)!;
        if (data.TryGet("title", out var title) && title is PhpMap titles && data.TryGet("body", out var body) && body is PhpMap bodies)
        {
            data.Set("title", Localised(titles, locale));
            data.Set("body", Localised(bodies, locale));
            if (dashboard)
            {
                // The dashboard's resource decodes the sender instead (json_decode of the stored JSON string; null when absent).
                data.Set("sender_data", data.TryGet("sender_data", out var sender) ? RequestInputReader.JsonColumn(sender as string) : null);
            }
            else
            {
                data.Set("order_id", data.TryGet("notify_id", out var notifyId) && PhpInput.Truthy(notifyId) ? notifyId : null);
            }
        }

        var created = Riyadh(n.CreatedAt);
        var now = Riyadh(clock.GetUtcNow().UtcDateTime);
        var resource = Php.Obj(
            ("id", n.Uuid.ToString("D")),
            ("created_time", LaravelDates.DiffForHumans(created, now, locale)),
            ("created_at", LaravelDates.Format(created, "d/m/Y")),
            ("read_at", n.ReadAt is { } read ? LaravelDates.ToJson(Riyadh(read)) : null),
            ("is_readed", n.ReadAt is not null));
        foreach (var (key, value) in data.Entries)
        {
            if (!resource.TryGet(key, out _))
            {
                resource.Set(key, value);
            }
        }

        return resource;
    }

    private static object? Localised(PhpMap texts, string locale) =>
        texts.TryGet(locale, out var text) ? text : throw new InvalidOperationException("Undefined array key \"" + locale + "\"");

    private static DateTime Riyadh(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), LaravelDates.Riyadh);

    private static string Deleted(RequestLocale locale) => LaravelTranslator.Default.Get("api.messages.deleted_successfully", locale.Value);
}
