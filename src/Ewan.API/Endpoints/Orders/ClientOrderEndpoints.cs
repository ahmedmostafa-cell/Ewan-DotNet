using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Account;
using Ewan.API.Endpoints.Carts;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Orders;

/// <summary>S-043: checkout and card confirmation for the token user (Laravel's <c>auth:api</c> client routes).</summary>
public static class ClientOrderEndpoints
{
    /// <summary>The <c>order_status</c> timeline: Laravel's fixed order, each with its icon file.</summary>
    private static readonly (string Key, string Icon)[] Timeline =
    [
        ("pending", "pending.png"), ("preparing", "vuesax-linear-refresh-circle.png"), ("exit_from_the_store", "vuesax-linear-refresh-circle.png"),
        ("in_the_way", "shipping.png"), ("delivered", "vuesax-linear-bag-2.png"), ("finished", "completed.png"), ("client_cancel", "cancel.png"),
        ("provider_cancel", "cancel.png"), ("provider_reject", "cancel.png"),
    ];

    public static IEndpointRouteBuilder MapClientOrders(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        api.MapPost("/api/client/orders", Store);
        api.MapPost("/api/client/orders/{id}/is_payment", IsPayment);
        return routes;
    }

    private static async Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk, INotificationWriter notifications)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new PlaceOrder(new LaravelValidationData(http.LaravelInput()), user.Id, locale.Value), http.RequestAborted);
        if (outcome.Placed is not { } placed)
        {
            var message = LaravelTranslator.Default.Get(outcome.Refusal!, locale.Value);
            return new PhpJsonResult(outcome.DataFirst
                ? Php.Obj(("status", "fail"), ("data", null), ("message", message))
                : Php.Obj(("status", "fail"), ("message", message), ("data", null)), StatusCodes.Status422UnprocessableEntity);
        }

        var root = ProviderProductEndpoints.Root(http);
        await NotifyAsync(placed, root, disk, notifications, http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Order(placed.View, root, locale.Value, disk)), ("status", "success"),
            ("message", LaravelTranslator.Default.Get("api.messages.send_successfully", locale.Value))));
    }

    private static async Task<IResult> IsPayment(string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new ConfirmCardPayment(id, new LaravelValidationData(http.LaravelInput()), user.Id, locale.Value), http.RequestAborted);
        var message = LaravelTranslator.Default.Get(outcome.Message, locale.Value);
        return outcome.View is { } view
            ? new PhpJsonResult(Php.Obj(("data", Order(view, ProviderProductEndpoints.Root(http), locale.Value, disk)), ("status", "success"), ("message", message)))
            : new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", message)), StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary>
    /// <c>notifyProvider</c> for every order of the checkout (decision 3): the provider's database
    /// <c>ChangeOrderStatusNotification</c>, then a <c>ManagementNotification</c> to each staff account.
    /// </summary>
    private static async Task NotifyAsync(PlacedCheckout placed, string root, IPublicDisk disk, INotificationWriter notifications, CancellationToken cancellationToken)
    {
        var client = placed.Client;
        var avatar = Avatar(client, root, disk);

        // The staff copy carries the client as a JSON string: the selected columns, then the model's appends.
        var sender = PhpJson.Serialize(Php.Obj(("phone", client.Phone), ("full_name", client.FullName), ("phone_code", client.PhoneCode), ("avatar", avatar),
            ("image", root + "/dashboardAssets/images/backgrounds/avatar.jpg"), ("name", client.FullName)));
        foreach (var order in placed.Orders)
        {
            PhpMap Text(string part) => Php.Obj(("ar", Pending(part, order.Id, client, "ar")), ("en", Pending(part, order.Id, client, "en")));
            var provider = Php.Obj(("sender_data", Php.Obj(("id", client.Id), ("full_name", client.FullName), ("avatar", avatar))), ("title", Text("title")),
                ("body", Text("body")), ("notify_type", "client"), ("notify_status", order.Status), ("notify_id", order.Id));
            await notifications.WriteAsync(@"App\Notifications\Order\Client\ChangeOrderStatusNotification", (ulong)order.ProviderUserId, PhpJson.Serialize(provider),
                cancellationToken);

            var staff = PhpJson.Serialize(Php.Obj(("sender_data", sender), ("notify_type", "order"), ("notify_id", order.Id), ("title", Text("title")), ("body", Text("body"))));
            foreach (var staffId in placed.StaffIds)
            {
                await notifications.WriteAsync(@"App\Notifications\ManagementNotification", (ulong)staffId, staff, cancellationToken);
            }
        }
    }

    private static string Pending(string part, long orderId, User client, string locale) =>
        LaravelTranslator.Default.Get($"dashboard.provider.order.notifications.{part}.pending", locale,
            new Dictionary<string, string> { ["order_id"] = orderId.ToString(System.Globalization.CultureInfo.InvariantCulture), ["client_name"] = client.FullName });

    /// <summary>The user's <c>avatar</c> attribute: the uploaded avatar, else the dashboard's default.</summary>
    private static string Avatar(User user, string root, IPublicDisk disk) =>
        user.AvatarFile is { } file ? disk.Url("images/user/" + file, root) : root + "/dashboardAssets/images/backgrounds/avatar.jpg";

    /// <summary>
    /// Client <c>Order/OrderResource</c>. Returns are S-044's: a new order has none, so <c>item_returned</c> is false and
    /// <c>return_order_items</c> empty.
    /// </summary>
    internal static PhpMap Order(ClientOrderView view, string root, string locale, IPublicDisk disk)
    {
        var o = view.Order;
        string T(string key) => LaravelTranslator.Default.Get(key, locale);
        return Php.Obj(
            ("id", o.Id),
            ("is_payment", o.IsPayment),
            ("is_payment_trans", T("api.orders." + o.IsPayment)),
            ("pay_type", o.PayType),
            ("status", o.Status),
            ("status_trans", T("api.orders.status." + o.Status)),
            ("desc_status_trans", T("api.orders.status.desc." + o.Status)),
            ("icon", Icon(o.Status, root)),
            ("item_returned", false),
            ("note", o.Notes),
            ("address", view.Address is { } address ? ClientAccountEndpoints.Address(address, root, locale, disk) : null),
            ("distance", (double)o.Distance.GetValueOrDefault()),
            ("price_details", Prices(view.Prices, locale)),
            ("items", Php.List(view.Lines.Select(line => (object?)Item(line, view, root, locale, disk)))),
            ("user_cancel_reason", null),
            ("provider_reject_reason", o.RejectReason),
            ("return_order_items", Php.List([])),
            ("order_status", Php.List(Timeline.Select(step => (object?)Php.Obj(
                ("key", step.Key),
                ("value", T("api.orders.status." + step.Key)),
                ("desc", T("api.orders.status.desc." + step.Key)),
                ("status", step.Key == o.Status ? "in_progress" : view.History.Contains(step.Key) ? "done" : "waiting"),
                ("icon", root + "/dashboardAssets/order_icons/" + step.Icon))))));
    }

    /// <summary><c>OrderPriceResource</c>: <c>total_item_price_after_discount</c> is never written (0); nothing is returned yet.</summary>
    private static PhpMap Prices(ClientOrderPrices p, string locale) => Php.Obj(
        ("id", p.Id),
        ("coupon_price", (double)p.CouponPrice),
        ("vat_percentage", (double)p.VatPercentage),
        ("vat_price", (double)p.VatPrice),
        ("total_item_price_before_discount", (double)p.ItemsTotal),
        ("total_item_price_after_discount", 0d),
        ("app_percentage", (double)p.AppPercentage),
        ("app_price", (double)p.AppPrice),
        ("shipping_price", (double)p.Shipping),
        ("total_price", (double)p.Total),
        ("total_price_after_returned", 0L),
        ("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale)));

    /// <summary><c>OrderItemResource</c>: the viewer's rating of the line in this order.</summary>
    private static PhpMap Item(ClientOrderLine line, ClientOrderView view, string root, string locale, IPublicDisk disk) => Php.Obj(
        ("id", line.Item.Id),
        ("product_detail", CartEndpoints.Detail(line.Variant, line.Listing, view.Catalog, locale, root, disk)),
        ("main_price", (double)line.Item.MainPrice),
        ("quantity", (double)line.Item.Quantity),
        ("note", null),
        ("have_offer", line.Item.HaveOffer),
        ("price", (double)line.Item.Price),
        ("total_price", (double)line.Item.TotalPrice),
        ("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale)),
        ("is_rated", line.Rate is null ? 0L : 1L),
        ("rate", (long)line.Rate.GetValueOrDefault()));

    /// <summary><c>OrderStatusIcon</c>: <c>exit_from_the_store</c> has no case (null).</summary>
    private static string? Icon(string status, string root) => status switch
    {
        "pending" => root + "/dashboardAssets/order_icons/pending.png",
        "preparing" => root + "/dashboardAssets/order_icons/vuesax-linear-refresh-circle.png",
        "in_the_way" => root + "/dashboardAssets/order_icons/shipping.png",
        "delivered" => root + "/dashboardAssets/order_icons/vuesax-linear-bag-2.png",
        "finished" => root + "/dashboardAssets/order_icons/completed.png",
        "client_cancel" or "provider_cancel" or "provider_reject" => root + "/dashboardAssets/order_icons/cancel.png",
        _ => null,
    };
}
