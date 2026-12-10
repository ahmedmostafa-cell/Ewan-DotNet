using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Accounting;
using Ewan.Application.Features.Common;
using Ewan.Application.Localization;
using Mediator;

namespace Ewan.API.Endpoints.Accounting;

/// <summary>
/// F-04: the accountant's per-vendor statement and payouts (rev 4 §3, R-01 §8.6). New routes (approved additions) gated by
/// the <c>accounting.*</c> keys.
/// </summary>
public static class VendorStatementEndpoints
{
    public static IEndpointRouteBuilder MapVendorStatements(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/accounting/vendors", Index);
        dashboard.MapGet("/api/dashboard/accounting/vendors/{provider}", Show);
        dashboard.MapPost("/api/dashboard/accounting/vendors/{provider}/payouts", Payout);
        return routes;
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new VendorPageQuery(new LaravelValidationData(input), input.GetString("keyword"), PhpInput.Truthy(input.GetString("has_balance")),
            LaravelPaginator.CurrentPage(input.Get("page")), locale.Value), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(r => (object?)Row(r)).ToList(), page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value,
            Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> Show(string provider, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var input = http.LaravelInput();
        var statement = await mediator.Send(new VendorStatementQuery(provider, new LaravelValidationData(input), LaravelPaginator.CurrentPage(input.Get("page")), locale.Value),
            http.RequestAborted);
        var entries = LaravelPaginator.ResourceCollection(
            statement.Entries.Select(l => (object?)Line(l, locale.Value)).ToList(), statement.EntriesTotal, statement.PerPage, statement.Page, PageUrl.Of(http), locale.Value,
            Php.Obj());
        return new PhpJsonResult(Php.Obj(("data", Row(statement.Row)), ("entries", entries), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Payout(string provider, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var row = await mediator.Send(new RecordVendorPayout(provider, new LaravelValidationData(http.LaravelInput()), staff.Id, locale.Value), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Row(row)), ("status", "success"), ("message", LaravelTranslator.Default.Get("dashboard.messages.payout_recorded", locale.Value))));
    }

    /// <summary>Decision 1: the vendor and the period's figures (money as numbers).</summary>
    internal static PhpMap Row(VendorRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var (v, f) = (row.Vendor, row.Figures);
        return Php.Obj(
            ("id", v.Id),
            ("name", v.Name),
            ("store_name", v.StoreName),
            ("phone_code", v.PhoneCode),
            ("phone", v.Phone),
            ("orders_count", f.OrdersCount),
            ("orders_total", (double)f.OrdersTotal),
            ("delivered_count", f.DeliveredCount),
            ("sales", (double)f.Sales),
            ("commission", (double)f.Commission),
            ("returns", (double)f.Returns),
            ("cash_collected", (double)f.CashCollected),
            ("paid", (double)f.Paid),
            ("balance", (double)f.Balance));
    }

    private static string TypeKey(string type) => type switch
    {
        "sale" => "dashboard.messages.ledger_sale",
        "commission" => "dashboard.messages.ledger_commission",
        "sale_reversal" => "dashboard.messages.ledger_sale_reversal",
        "commission_reversal" => "dashboard.messages.ledger_commission_reversal",
        _ => "dashboard.messages.ledger_payout",
    };

    /// <summary>Decision 2: one ledger row, with its payout when it is one.</summary>
    internal static PhpMap Line(LedgerLine line, string locale)
    {
        ArgumentNullException.ThrowIfNull(line);
        var e = line.Entry;
        return Php.Obj(
            ("id", e.Id),
            ("type", e.Type),
            ("type_trans", LaravelTranslator.Default.Get(TypeKey(e.Type), locale)),
            ("amount", (double)e.Amount),
            ("order_id", e.OrderId),
            ("return_id", e.ReturnId),
            ("payout", line.Payout is { } p ? Php.Obj(("id", p.Id), ("method", p.Method), ("reference", p.Reference), ("note", p.Note)) : null),
            ("created_at", CountryResources.Date(e.CreatedAt)));
    }
}
