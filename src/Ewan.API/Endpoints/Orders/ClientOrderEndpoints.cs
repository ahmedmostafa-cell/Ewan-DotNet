using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Account;
using Ewan.API.Endpoints.Carts;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Orders;

/// <summary>
/// S-043: checkout and card confirmation; S-044: the client's order list, order, cancellation and the dashboard client's
/// orders (Laravel's <c>auth:api</c> client routes and the dashboard's).
/// </summary>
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
        api.MapGet("/api/client/orders", Index);
        api.MapGet("/api/client/orders/{id}", Show);
        api.MapPost("/api/client/orders/cancel_order/{order_id}", Cancel);
        api.MapPost("/api/client/orders/{order}/confirm_receipt", ConfirmReceipt);
        routes.MapDashboard().RequireLaravelAuth().MapGet("/api/dashboard/client_orders/{id}", DashboardIndex);
        return routes;
    }

    /// <summary>The list's <c>available_status</c> filters: key, translated label and the statuses each covers.</summary>
    internal static readonly (string Key, string[] Statuses)[] Available =
    [
        ("pending", ["pending"]), ("preparing", ["preparing"]), ("exit_from_the_store", ["exit_from_the_store"]), ("in_the_way", ["in_the_way"]),
        ("delivered", ["delivered"]), ("finished", ["finished"]), ("canceled", ["client_cancel", "provider_cancel", "provider_reject"]), ("returned", ["returned"]),
    ];

    internal static OrderFilter Filter(HttpContext http)
    {
        var input = http.LaravelInput();
        string? Text(string key) => input.Get(key) is { } value ? PhpInput.Text(value) : null;
        return new OrderFilter(Text("from_date"), Text("to_date"), Text("status"), Text("provider_id"), Text("pay_type"), Text("user_id"),
            LaravelPaginator.CurrentPage(input.Get("page")));
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var filter = Filter(http);
        var page = await mediator.Send(new ListClientOrders(user.Id, filter), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var body = Php.Obj(
            ("data", Php.List(page.Items.Select(o => (object?)SimpleOrder(o, root, locale.Value, disk)))),
            ("status", "success"),
            ("message", ""),
            ("available_status", AvailableStatus(locale.Value)));

        // Q-06 (QC F108): Laravel printed no page links, so the app never loaded page 2; it reads `linkss` (sic).
        return new PhpJsonResult(WithPages(body, page.Items.Count, page.Total, filter.Page, http, locale.Value, typo: true));
    }

    /// <summary>The status tabs both apps' order lists print.</summary>
    internal static PhpMap AvailableStatus(string locale) => Php.List(Available.Select(a => (object?)Php.Obj(
        ("key", a.Key), ("value", LaravelTranslator.Default.Get("api.orders.status." + a.Key, locale)), ("status", Php.List(a.Statuses.Select(x => (object?)x))))));

    /// <summary>
    /// Q-06 (QC F108, F227): appends Laravel's paginator <c>links</c> and <c>meta</c> to an order list Laravel printed without
    /// them; <paramref name="typo"/> adds the <c>linkss</c> copy the client app reads.
    /// </summary>
    internal static PhpMap WithPages(PhpMap body, int count, long total, int page, HttpContext http, string locale, bool typo)
    {
        var (links, meta) = LaravelPaginator.Pages(count, total, OrderFilter.PerPage, page, PageUrl.Of(http), locale);
        body.Set("links", links);
        body.Set("meta", meta);
        if (typo)
        {
            body.Set("linkss", links);
        }

        return body;
    }

    private static async Task<IResult> Show(string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new ShowClientOrder(id, user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Order(view, ProviderProductEndpoints.Root(http), locale.Value, disk)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Cancel(string order_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
        INotificationWriter notifications, IPushNotifier push)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new CancelClientOrder(order_id, new LaravelValidationData(http.LaravelInput()), user.Id, locale.Value), http.RequestAborted);
        if (outcome.View is not { } view)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", "")));
        }

        var root = ProviderProductEndpoints.Root(http);
        await NotifyProviderAsync("client_cancel", view.Order, outcome.Client!, outcome.ProviderLocale, root, disk, notifications, push, http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", Order(view, root, locale.Value, disk)),
            ("message", LaravelTranslator.Default.Get("dashboard.provider.order.client_cancel", locale.Value))));
    }

    /// <summary>F-03 decisions 1–3: the client confirms receipt; the store is told once, on the change.</summary>
    private static async Task<IResult> ConfirmReceipt(string order, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
        INotificationWriter notifications, IPushNotifier push)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new ConfirmReceipt(order, user.Id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        if (outcome.Changed)
        {
            await NotifyProviderAsync("receipt_confirmed", outcome.View.Order, outcome.Client, outcome.ProviderLocale, root, disk, notifications, push, http.RequestAborted);
        }

        return new PhpJsonResult(Php.Obj(("data", Order(outcome.View, root, locale.Value, disk)), ("status", "success"),
            ("message", LaravelTranslator.Default.Get("dashboard.messages.receipt_confirmed", locale.Value))));
    }

    private static async Task<IResult> DashboardIndex(string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var filter = Filter(http);
        var page = await mediator.Send(new DashboardClientOrders(id, filter, staff.Id), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Orders.Select(v => (object?)Order(v, root, locale.Value, disk)).ToList(), page.Total, OrderFilter.PerPage, page.Page,
            PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""), ("profit", (double)page.Profit))));
    }

    /// <summary>Client <c>SimpleOrderResource</c>.</summary>
    internal static PhpMap SimpleOrder(ClientOrderSummary summary, string root, string locale, IPublicDisk disk)
    {
        var o = summary.Order;
        string T(string key) => LaravelTranslator.Default.Get(key, locale);
        return Php.Obj(
            ("id", o.Id),
            ("status", o.Status),
            ("status_trans", T("api.orders.status." + o.Status)),
            ("desc_status_trans", T("api.orders.status.desc." + o.Status)),
            ("icon", Icon(o.Status, root)),
            ("total_price", (double)o.Total),
            ("currency", T("api.messages.EGP")),
            ("media", ProviderProductEndpoints.Media(summary.Media, root, disk)),
            ("item_returned", summary.Returned ? 1L : 0L),
            ("created_at", CountryResources.Date(o.CreatedAt)));
    }

    /// <summary>
    /// <c>clientCancel</c> (event <c>client_cancel</c>) and the return request's <c>notifyProvider</c> (<c>return_order</c>, S-047): the
    /// provider's database <c>Client\ChangeOrderStatusNotification</c> and its FCM push in the provider's locale (decision 7); no staff copy.
    /// </summary>
    internal static async Task NotifyProviderAsync(string eventKey, Order order, User client, string locale, string root, IPublicDisk disk, INotificationWriter notifications,
        IPushNotifier push, CancellationToken cancellationToken)
    {
        string Text(string part, string locale) => LaravelTranslator.Default.Get($"dashboard.provider.order.notifications.{part}.{eventKey}", locale,
            new Dictionary<string, string> { ["order_id"] = order.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), ["client_name"] = client.FullName });
        PhpMap Both(string part) => Php.Obj(("ar", Text(part, "ar")), ("en", Text(part, "en")));
        var data = Php.Obj(("sender_data", Php.Obj(("id", client.Id), ("full_name", client.FullName), ("avatar", Avatar(client, root, disk)))), ("title", Both("title")),
            ("body", Both("body")), ("notify_type", "client"), ("notify_status", order.Status), ("notify_id", order.Id));
        await notifications.WriteAsync(@"App\Notifications\Order\Client\ChangeOrderStatusNotification", (ulong)order.ProviderUserId, PhpJson.Serialize(data),
            cancellationToken);
        await push.PushAsync(Text("title", locale), Text("body", locale), [(ulong)order.ProviderUserId], PushData.Of("client", order.Status, order.Id), cancellationToken);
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

        var sender = StaffSender(client, root, disk);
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
    /// <summary>
    /// The <c>sender_data</c> of a staff (<c>ManagementNotification</c>) copy: <c>User::select('phone', 'full_name', 'phone_code')-&gt;first()-&gt;toJson()</c>
    /// — the selected columns, then the model's appends — as a JSON string.
    /// </summary>
    internal static string StaffSender(User user, string root, IPublicDisk disk) =>
        PhpJson.Serialize(Php.Obj(("phone", user.Phone), ("full_name", user.FullName), ("phone_code", user.PhoneCode), ("avatar", Avatar(user, root, disk)),
            ("image", root + "/dashboardAssets/images/backgrounds/avatar.jpg"), ("name", user.FullName)));

    internal static string Avatar(User user, string root, IPublicDisk disk) =>
        user.AvatarFile is { } file ? disk.Url("images/user/" + file, root) : root + "/dashboardAssets/images/backgrounds/avatar.jpg";

    /// <summary>
    /// Client <c>Order/OrderResource</c>; with <paramref name="provider"/>, the provider's (<c>pay_type_trans</c>, <c>client</c>,
    /// items without the viewer's rating). <c>item_returned</c> and <c>return_order_items</c> come from the order's return (S-047).
    /// </summary>
    internal static PhpMap Order(ClientOrderView view, string root, string locale, IPublicDisk disk, ProviderOrderView? provider = null)
    {
        var o = view.Order;
        string T(string key) => LaravelTranslator.Default.Get(key, locale);
        var fields = new List<(string, object?)>
        {
            ("id", o.Id),
            ("is_payment", o.IsPayment),
            ("is_payment_trans", T("api.orders." + o.IsPayment)),
            ("pay_type", o.PayType),
        };
        if (provider is not null)
        {
            fields.Add(("pay_type_trans", T("api.orders.pay_type." + o.PayType)));
        }

        fields.AddRange(
        [
            ("status", o.Status),
            ("status_trans", T("api.orders.status." + o.Status)),
            ("desc_status_trans", T("api.orders.status.desc." + o.Status)),
            ("icon", Icon(o.Status, root)),
            ("item_returned", view.Return is not null),
            ("note", o.Notes),
            ("address", view.Address is { } address ? ClientAccountEndpoints.Address(address, root, locale, disk) : null),
        ]);
        if (provider is not null)
        {
            fields.Add(("client", provider.Client is { } client ? CategoryEndpoints.SimpleUser(client, locale, root, disk) : null));
        }

        fields.AddRange(
        [
            ("distance", (double)o.Distance.GetValueOrDefault()),
            ("price_details", Prices(view.Prices, locale)),
            ("items", Php.List(view.Lines.Select(line => (object?)Item(line, view, root, locale, disk, provider is null)))),
            ("user_cancel_reason", null),
            ("provider_reject_reason", o.RejectReason),
            ("return_order_items", Php.List((view.Return?.Lines ?? []).Select(l => (object?)ReturnLine(l, view, root, locale, disk, provider is null)))),
            ("order_status", Php.List(Timeline.Select(step => (object?)Php.Obj(
                ("key", step.Key),
                ("value", T("api.orders.status." + step.Key)),
                ("desc", T("api.orders.status.desc." + step.Key)),
                ("status", step.Key == o.Status ? "in_progress" : view.History.Contains(step.Key) ? "done" : "waiting"),
                ("icon", root + "/dashboardAssets/order_icons/" + step.Icon))))),
        ]);
        if (provider is null)
        {
            // F-03 decision 5: the client sees the courier and whether a receipt can be confirmed (never the code itself).
            fields.AddRange(
            [
                ("delivery_agent", view.Agent is { } agent ? Php.Obj(("name", agent.Name), ("phone_code", agent.PhoneCode), ("phone", agent.Phone)) : null),
                ("can_confirm_receipt", ReceiptHandlers.CanConfirm(o)),
                ("receipt_confirmed_at", o.ReceiptConfirmedAt is { } confirmed ? DashboardOrderEndpoints.RiyadhTime(confirmed) : null),
            ]);
        }

        return Php.Obj([.. fields]);
    }

    /// <summary>
    /// <c>OrderPriceResource</c>: <c>total_item_price_after_discount</c> is never written (0); <c>total_price_after_returned</c> is 0 until
    /// a return line is accepted (PHP's <c>!= null</c> also prints a zero as 0).
    /// </summary>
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
        ("total_price_after_returned", p.AfterReturned is { } after && after != 0 ? (double)after : 0L),
        ("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale)));

    /// <summary>
    /// <c>ReturnOrderItemResource</c> (client's, or with <paramref name="rated"/> false the provider's): <c>reject_reason</c> is the store's
    /// stored reason, "" when none (Q-06, DEC-S047-6; Laravel never stored it, so it was always empty).
    /// </summary>
    internal static PhpMap ReturnLine(ClientReturnLine line, ClientOrderView view, string root, string locale, IPublicDisk disk, bool rated) => Php.Obj(
        ("id", line.Item.Id),
        ("item", Item(line.Line, view, root, locale, disk, rated)),
        ("returned_quantity", (long)line.Item.Quantity),
        ("returned_price", (double)line.Item.ReturnedPrice),
        ("status", line.Item.Status),
        ("status_trans", LaravelTranslator.Default.Get("api.orders.status." + line.Item.Status, locale)),
        ("reject_reason", line.Item.RejectReason ?? ""));

    /// <summary><c>OrderItemResource</c>: the client's adds the currency and the viewer's rating of the line; the dashboard's has neither.</summary>
    internal static PhpMap Item(ClientOrderLine line, ClientOrderView view, string root, string locale, IPublicDisk disk, bool rated, bool currency = true)
    {
        var item = Php.Obj(
        ("id", line.Item.Id),
        ("product_detail", CartEndpoints.Detail(line.Variant, line.Listing, view.Catalog, locale, root, disk)),
        ("main_price", (double)line.Item.MainPrice),
        ("quantity", (double)line.Item.Quantity),
        ("note", null),
        ("have_offer", line.Item.HaveOffer),
        ("price", (double)line.Item.Price),
        ("total_price", (double)line.Item.TotalPrice));
        if (currency)
        {
            item.Set("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale));
        }

        if (rated)
        {
            item.Set("is_rated", line.Rate is null ? 0L : 1L);
            item.Set("rate", (long)line.Rate.GetValueOrDefault());
        }

        return item;
    }

    /// <summary><c>OrderStatusIcon</c>: <c>exit_from_the_store</c> has no case (null).</summary>
    internal static string? Icon(string status, string root) => status switch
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
