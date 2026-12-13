using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.Ratings;
using Ewan.Application.Localization;
using Mediator;

namespace Ewan.API.Endpoints.RateTitles;

/// <summary>S-025: <c>Api/Dashboard/RateTitle/RateTitleController</c> (store answers 201: a resource of a model created in the request).</summary>
public static class RateTitleEndpoints
{
    public static IEndpointRouteBuilder MapRateTitles(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/rate_titles", async (HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            var input = http.LaravelInput();
            var page = await mediator.Send(new RateTitleList(input.GetString("keyword"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
            var items = page.Items.Select(t => (object?)RateTitle(t)).ToList();
            return new PhpJsonResult(LaravelPaginator.ResourceCollection(items, page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
        });
        dashboard.MapPost("/api/dashboard/rate_titles", (HttpContext http, IMediator mediator, RequestLocale locale) => Save(null, http, mediator, locale));
        dashboard.MapGet("/api/dashboard/rate_titles/{rate_title}", async (string rate_title, HttpContext http, IMediator mediator) =>
            Single(RateTitle(await mediator.Send(new FindRateTitle(Id(rate_title)), http.RequestAborted)), "", StatusCodes.Status200OK));
        dashboard.MapMethods("/api/dashboard/rate_titles/{rate_title}", ["PUT", "PATCH"], (string rate_title, HttpContext http, IMediator mediator, RequestLocale locale) =>
            Save(Id(rate_title), http, mediator, locale));
        dashboard.MapDelete("/api/dashboard/rate_titles/{rate_title}", async (string rate_title, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DestroyRateTitle(Id(rate_title)), http.RequestAborted);
            return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))));
        });
        return routes;
    }

    /// <summary>RateTitleResource: id, created_at (Y-m-d), then <c>{title}</c> per locale (null when empty).</summary>
    internal static PhpMap RateTitle(RateTitleDetail title)
    {
        var map = Php.Obj(("id", title.Id), ("created_at", CountryResources.Date(title.CreatedAt)));
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            map.Set(locale, Php.Obj(("title", CountryResources.Nullable(title.Titles.GetValueOrDefault(locale)))));
        }

        return map;
    }

    private static async Task<IResult> Save(long? id, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var saved = await mediator.Send(new SaveRateTitle(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        if (saved is null)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale.Value))),
                StatusCodes.Status422UnprocessableEntity);
        }

        return id is null
            ? Single(RateTitle(saved), LaravelTranslator.Default.Get("dashboard.messages.success_add", locale.Value), StatusCodes.Status201Created)
            : Single(RateTitle(saved), LaravelTranslator.Default.Get("dashboard.messages.success_update", locale.Value), StatusCodes.Status200OK);
    }

    private static PhpJsonResult Single(PhpMap item, string message, int status) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)), status);

    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;
}
