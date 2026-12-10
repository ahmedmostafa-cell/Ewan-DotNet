using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Delivery;
using Ewan.Application.Localization;
using Mediator;

namespace Ewan.API.Endpoints.Delivery;

/// <summary>
/// F-01: delivery men for the admin dashboard (rev 4 §3; no login, no app). New routes (approved additions) in the house
/// dashboard resource shape, gated by the <c>delivery_agents.*</c> permission keys.
/// </summary>
public static class DeliveryAgentEndpoints
{
    public static IEndpointRouteBuilder MapDeliveryAgents(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/delivery_agents", Index);
        dashboard.MapPost("/api/dashboard/delivery_agents", Store);
        dashboard.MapGet("/api/dashboard/delivery_agents_without_pagination", Active);
        dashboard.MapGet("/api/dashboard/delivery_agents/{delivery_agent}", Show);
        dashboard.MapMethods("/api/dashboard/delivery_agents/{delivery_agent}", ["PUT", "PATCH"], Update);
        dashboard.MapDelete("/api/dashboard/delivery_agents/{delivery_agent}", Destroy);
        return routes;
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var input = http.LaravelInput();
        bool? active = input.GetString("is_active") switch { "1" => true, "0" => false, _ => null };
        var page = await mediator.Send(new DeliveryAgentPageQuery(input.GetString("keyword"), active, LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(a => (object?)Resource(a)).ToList(),
            page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> Active(HttpContext http, IMediator mediator)
    {
        var agents = await mediator.Send(new ActiveDeliveryAgents(), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Php.List(agents.Select(a => (object?)Resource(a)))), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Show(string delivery_agent, HttpContext http, IMediator mediator) =>
        Single(await mediator.Send(new FindDeliveryAgent(Id(delivery_agent)), http.RequestAborted), "");

    private static Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale) =>
        Save(null, "dashboard.messages.success_add", http, mediator, locale);

    private static Task<IResult> Update(string delivery_agent, HttpContext http, IMediator mediator, RequestLocale locale) =>
        Save(Id(delivery_agent), "dashboard.messages.success_update", http, mediator, locale);

    private static async Task<IResult> Save(long? id, string messageKey, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var saved = await mediator.Send(new SaveDeliveryAgent(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return Single(saved, LaravelTranslator.Default.Get(messageKey, locale.Value));
    }

    private static async Task<IResult> Destroy(string delivery_agent, HttpContext http, IMediator mediator, RequestLocale locale) =>
        await mediator.Send(new DestroyDeliveryAgent(Id(delivery_agent)), http.RequestAborted)
            ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))))
            : new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale.Value))), StatusCodes.Status422UnprocessableEntity);

    /// <summary>F-01 decision 2: <c>id, name, phone_code, phone, is_active, orders_count, created_at</c>.</summary>
    internal static PhpMap Resource(DeliveryAgentView agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        return Php.Obj(
            ("id", agent.Id),
            ("name", agent.Name),
            ("phone_code", agent.PhoneCode),
            ("phone", agent.Phone),
            ("is_active", agent.IsActive),
            ("orders_count", agent.OrdersCount),
            ("created_at", CountryResources.Date(agent.CreatedAtUtc)));
    }

    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    private static PhpJsonResult Single(DeliveryAgentView agent, string message) =>
        new(Php.Obj(("data", Resource(agent)), ("status", "success"), ("message", message)));
}
