using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Orders;
using Ewan.Application.Features.Accounting;
using Ewan.Application.Localization;
using Mediator;

namespace Ewan.API.Endpoints.Accounting;

/// <summary>
/// F-05: the accountant records the cash couriers hand in (R-01 §7.8). New routes (approved additions) gated by the
/// <c>cash_collections.*</c> keys.
/// </summary>
public static class CashCollectionEndpoints
{
    public static IEndpointRouteBuilder MapCashCollections(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/cash_collections/pending", Pending);
        dashboard.MapGet("/api/dashboard/cash_collections", Index);
        dashboard.MapPost("/api/dashboard/cash_collections", Store);
        dashboard.MapPost("/api/dashboard/cash_collections/{collection}/correct", Correct);
        return routes;
    }

    private static async Task<IResult> Pending(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new PendingCashQuery(input.GetString("delivery_agent_id"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(p => (object?)Php.Obj(
                ("id", p.OrderId),
                ("total", (double)p.Expected),
                ("delivered_at", p.DeliveredAt is { } at ? DashboardOrderEndpoints.RiyadhTime(at) : null),
                ("delivery_agent", Courier(p.Courier)),
                ("client", Php.Obj(("id", p.Client.Id), ("name", p.Client.Name))),
                ("provider", Php.Obj(("id", p.Provider.Id), ("name", p.Provider.Name))))).ToList(),
            page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value,
            Php.Obj(("status", "success"), ("message", ""), ("totals", Php.Obj(("count", page.Total), ("expected", (double)page.Expected))))));
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new CashCollectionQuery(new LaravelValidationData(input), input.GetString("delivery_agent_id"),
            LaravelPaginator.CurrentPage(input.Get("page")), locale.Value), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(v => (object?)Resource(v)).ToList(), page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value,
            Php.Obj(("status", "success"), ("message", ""), ("totals", Php.Obj(
                ("expected", (double)page.Expected), ("collected", (double)page.Collected), ("difference", (double)(page.Collected - page.Expected)))))));
    }

    private static async Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new RecordCash(new LaravelValidationData(http.LaravelInput()), staff.Id, locale.Value), http.RequestAborted);
        return Single(view, "dashboard.messages.cash_recorded", locale.Value);
    }

    private static async Task<IResult> Correct(string collection, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new CorrectCash(collection, new LaravelValidationData(http.LaravelInput()), staff.Id, locale.Value), http.RequestAborted);
        return Single(view, "dashboard.messages.cash_corrected", locale.Value);
    }

    private static PhpJsonResult Single(CashView view, string message, string locale) =>
        new(Php.Obj(("data", Resource(view)), ("status", "success"), ("message", LaravelTranslator.Default.Get(message, locale))));

    /// <summary>Decision 4: one collection row.</summary>
    internal static PhpMap Resource(CashView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var r = view.Row;
        return Php.Obj(
            ("id", r.Id),
            ("order_id", r.OrderId),
            ("delivery_agent", Courier(view.Courier)),
            ("expected_amount", (double)r.ExpectedAmount),
            ("collected_amount", (double)r.CollectedAmount),
            ("difference", (double)(r.CollectedAmount - r.ExpectedAmount)),
            ("collected_at", DashboardOrderEndpoints.RiyadhTime(r.CollectedAt)),
            ("recorded_by", Php.Obj(("id", view.RecordedBy.Id), ("name", view.RecordedBy.Name))),
            ("note", r.Note),
            ("corrects_id", r.CorrectsCollectionId));
    }

    private static PhpMap? Courier(CourierBrief? courier) =>
        courier is null ? null : Php.Obj(("id", courier.Id), ("name", courier.Name), ("phone", courier.Phone));
}
