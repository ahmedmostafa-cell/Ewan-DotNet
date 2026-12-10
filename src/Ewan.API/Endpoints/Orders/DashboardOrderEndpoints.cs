using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Account;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Delivery;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Orders;

/// <summary>S-046: the dashboard's orders (list, show, delete).</summary>
public static class DashboardOrderEndpoints
{
    /// <summary>The dashboard resource's five steps.</summary>
    private static readonly (string Key, string Icon)[] Timeline =
    [
        ("pending", "pending.png"), ("preparing", "vuesax-linear-refresh-circle.png"), ("in_the_way", "shipping.png"), ("delivered", "vuesax-linear-bag-2.png"),
        ("finished", "completed.png"),
    ];

    public static IEndpointRouteBuilder MapDashboardOrders(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/orders", Index);
        dashboard.MapGet("/api/dashboard/orders/{order}", Show);
        dashboard.MapDelete("/api/dashboard/orders/{order}", Destroy);
        dashboard.MapPost("/api/dashboard/orders/assign_delivery_agent", (HttpContext http, IMediator mediator, RequestLocale locale) => Assign(false, http, mediator, locale));
        dashboard.MapPost("/api/dashboard/orders/unassign_delivery_agent", (HttpContext http, IMediator mediator, RequestLocale locale) => Assign(true, http, mediator, locale));
        dashboard.MapGet("/api/dashboard/delivery_agents/{delivery_agent}/sheet", Sheet);
        dashboard.MapPost("/api/dashboard/orders/{order}/mark_delivered", MarkDelivered);
        return routes;
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var code = http.LaravelInput().Get("match_order_code") is { } raw ? PhpInput.Text(raw) : null;
        var agent = http.LaravelInput().Get("delivery_agent_id") is { } rawAgent ? PhpInput.Text(rawAgent) : null;
        var page = await mediator.Send(new ListDashboardOrders(ClientOrderEndpoints.Filter(http), code, staff.Id, agent), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(page.Orders.Select(v => (object?)Order(v, root, locale.Value, disk)).ToList(), page.Total,
            OrderFilter.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> Show(string order, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new ShowDashboardOrder(order, staff.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Order(view, ProviderProductEndpoints.Root(http), locale.Value, disk)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Destroy(string order, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        string T(string key) => LaravelTranslator.Default.Get(key, locale.Value);
        return await mediator.Send(new DeleteDashboardOrder(order), http.RequestAborted)
            ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", T("dashboard.messages.deleted_successfully"))))
            : new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", T("dashboard.messages.something_went_wrong_please_try_again"))),
                StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary>F-02 decisions 1–3: assign or unassign a batch; <c>data.count</c> = orders changed.</summary>
    private static async Task<IResult> Assign(bool unassign, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var count = await mediator.Send(new AssignOrders(new LaravelValidationData(http.LaravelInput()), unassign, locale.Value), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Php.Obj(("count", count))), ("status", "success"),
            ("message", LaravelTranslator.Default.Get("dashboard.messages.success_update", locale.Value))));
    }

    /// <summary>F-03 decision 4: staff deliver an order with a courier without the client's code.</summary>
    private static async Task<IResult> MarkDelivered(string order, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new MarkOrderDelivered(order, staff.Id, locale.Value), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", null), ("status", "success"), ("message", LaravelTranslator.Default.Get("dashboard.messages.order_marked_delivered", locale.Value))));
    }

    /// <summary>F-02 decision 6: the print sheet of a delivery man's open orders (the admin page prints it).</summary>
    private static async Task<IResult> Sheet(string delivery_agent, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk, TimeProvider clock)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var id = long.TryParse(delivery_agent, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : -1;
        var sheet = await mediator.Send(new DeliverySheet(id, staff.Id), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        string T(string key) => LaravelTranslator.Default.Get(key, locale.Value);
        var orders = sheet.Orders.Select(v =>
        {
            var (view, o) = (v.Order, v.Order.Order);
            var collect = AmountToCollect(o.PayType, o.IsPayment, view.Prices.Total);
            return (Collect: collect, Map: Php.Obj(
                ("id", o.Id),
                ("status", o.Status),
                ("status_trans", T("api.orders.status." + o.Status)),
                ("pay_type", o.PayType),
                ("pay_type_trans", T("api.orders.pay_type." + o.PayType)),
                ("is_payment", o.IsPayment),
                ("client", v.Client is { } client ? Php.Obj(("id", client.Id), ("name", client.FullName), ("phone_code", client.PhoneCode), ("phone", client.Phone)) : null),
                ("provider", v.Provider is { } provider ? Php.Obj(("id", provider.Id), ("name", provider.FullName), ("phone_code", provider.PhoneCode), ("phone", provider.Phone)) : null),
                ("address", view.Address is { } address ? ClientAccountEndpoints.Address(address, root, locale.Value, disk) : null),
                ("items", Php.List(view.Lines.Select(line => (object?)ClientOrderEndpoints.Item(line, view, root, locale.Value, disk, rated: false, currency: false)))),
                ("total_price", (double)view.Prices.Total),
                ("amount_to_collect", (double)collect),
                ("receipt_code", o.ReceiptCode),
                ("qr_value", o.ReceiptCode),
                ("assigned_at", o.AssignedAt is { } at ? RiyadhTime(at) : null)));
        }).ToList();
        return new PhpJsonResult(Php.Obj(
            ("data", Php.Obj(
                ("delivery_agent", Php.Obj(("id", sheet.Agent.Id), ("name", sheet.Agent.Name), ("phone_code", sheet.Agent.PhoneCode), ("phone", sheet.Agent.Phone))),
                ("orders", Php.List(orders.Select(o => (object?)o.Map))),
                ("orders_count", orders.Count),
                ("amount_to_collect", (double)orders.Sum(o => o.Collect)),
                ("printed_at", RiyadhTime(clock.GetUtcNow().UtcDateTime)))),
            ("status", "success"), ("message", "")));
    }

    /// <summary>F-02 decision 6: cash the courier collects — the total of a cash order not yet paid, else nothing.</summary>
    internal static decimal AmountToCollect(string payType, string isPayment, decimal total) =>
        payType == "cash" && isPayment != "paid" ? total : 0m;

    /// <summary>F-02: <c>Y-m-d H:i</c> in Riyadh.</summary>
    internal static string RiyadhTime(DateTime utc) =>
        LaravelDates.Format(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), LaravelDates.Riyadh), "Y-m-d H:i");

    /// <summary><c>Dashboard/Order/OrderResource</c> (+ F-02 decision 5: delivery man, assignment time, receipt code).</summary>
    private static PhpMap Order(DashboardOrderView v, string root, string locale, IPublicDisk disk)
    {
        var (view, o, p) = (v.Order, v.Order.Order, v.Order.Prices);
        string T(string key) => LaravelTranslator.Default.Get(key, locale);
        return Php.Obj(
            ("id", o.Id),
            ("match_order_code", v.MatchCode),
            ("is_payment", o.IsPayment),
            ("is_payment_trans", T("api.orders." + o.IsPayment)),
            ("pay_type", o.PayType),
            ("pay_type_trans", T("api.orders.pay_type." + o.PayType)),
            ("status", o.Status),
            ("status_trans", T("api.orders.status." + o.Status)),
            ("desc_status_trans", T("api.orders.status.desc." + o.Status)),
            ("icon", ClientOrderEndpoints.Icon(o.Status, root)),
            ("note", o.Notes),
            ("address", view.Address is { } address ? ClientAccountEndpoints.Address(address, root, locale, disk) : null),
            ("client", v.Client is { } client ? CategoryEndpoints.SimpleUser(client, locale, root, disk) : null),
            ("provider", v.Provider is { } provider ? CategoryEndpoints.SimpleUser(provider, locale, root, disk) : null),
            ("distance", (double)o.Distance.GetValueOrDefault()),
            ("price_details", Php.Obj(
                ("id", p.Id),
                ("discount_value", (double)p.CouponPrice),
                ("vat_percentage", (double)p.VatPercentage),
                ("vat_price", (double)p.VatPrice),
                ("total_item_price_before_discount", (double)p.ItemsTotal),
                ("total_item_price_after_discount", 0d),
                ("app_percentage", (double)p.AppPercentage),
                ("app_price", (double)p.AppPrice),
                ("shipping_price", (double)p.Shipping),
                ("total_price", (double)p.Total),
                ("currency", T("api.messages.EGP")))),
            ("items", Php.List(view.Lines.Select(line => (object?)ClientOrderEndpoints.Item(line, view, root, locale, disk, rated: false, currency: false)))),
            ("user_cancel_reason", null),
            ("provider_reject_reason", o.RejectReason),
            ("order_status", Php.List(Timeline.Select(step => (object?)Php.Obj(
                ("key", step.Key),
                ("value", T("api.orders.status." + step.Key)),
                ("desc", T("api.orders.status.desc." + step.Key)),
                ("status", step.Key == o.Status ? "in_progress" : view.History.Contains(step.Key) ? "done" : "waiting"),
                ("icon", root + "/dashboardAssets/order_icons/" + step.Icon))))),
            ("delivery_agent", v.Agent is { } agent ? Php.Obj(("id", agent.Id), ("name", agent.Name), ("phone_code", agent.PhoneCode), ("phone", agent.Phone)) : null),
            ("assigned_at", o.AssignedAt is { } at ? RiyadhTime(at) : null),
            ("receipt_code", o.ReceiptCode));
    }
}
