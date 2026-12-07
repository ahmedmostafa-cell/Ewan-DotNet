using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Account;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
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
        return routes;
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var code = http.LaravelInput().Get("match_order_code") is { } raw ? PhpInput.Text(raw) : null;
        var page = await mediator.Send(new ListDashboardOrders(ClientOrderEndpoints.Filter(http), code, staff.Id), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(page.Orders.Select(v => (object?)Order(v, root, locale.Value, disk)).ToList(), page.Total,
            OrderFilter.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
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

    /// <summary><c>Dashboard/Order/OrderResource</c>.</summary>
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
                ("icon", root + "/dashboardAssets/order_icons/" + step.Icon))))));
    }
}
