using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Errors;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.Payments;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Mediator;

namespace Ewan.API.Endpoints.Orders;

/// <summary>F-06 Tabby and F-07 Tamara: session, confirmation by the app, and the gateway's webhook — the same three routes per gateway.</summary>
public static class InstallmentEndpoints
{
    public static IEndpointRouteBuilder MapInstallments(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        var hooks = routes.MapLaravelApi();
        foreach (var gateway in InstallmentMethods.All.Order(StringComparer.Ordinal))
        {
            api.MapPost($"/api/client/orders/{{id}}/{gateway}", (string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth) =>
                StartAsync(gateway, id, http, mediator, locale, auth));
            api.MapPost($"/api/client/orders/{{id}}/{gateway}/confirm", (string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
                ConfirmAsync(gateway, id, http, mediator, locale, auth, disk));
            hooks.MapPost($"/api/webhooks/{gateway}", (HttpContext http, IMediator mediator, IEnumerable<IInstallmentGateway> gateways, RequestLocale locale) =>
                WebhookAsync(gateway, http, mediator, gateways, locale));
        }

        return routes;
    }

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);

    private static PhpJsonResult Fail(string key, RequestLocale locale) =>
        new(Php.Obj(("status", "fail"), ("message", T(key, locale)), ("data", null)), StatusCodes.Status422UnprocessableEntity);

    private static async Task<IResult> StartAsync(string gateway, string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var start = await mediator.Send(new StartInstallment(gateway, id, user.Id, locale.Value), http.RequestAborted);
        return start.Refusal is { } refusal
            ? Fail(refusal, locale)
            : new PhpJsonResult(Php.Obj(("status", "success"), ("message", ""), ("data", Php.Obj(("payment_id", start.PaymentId), ("payment_url", start.Url)))));
    }

    private static async Task<IResult> ConfirmAsync(string gateway, string id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var input = new LaravelValidationData(http.LaravelInput());
        await LaravelValidator.ValidateAsync(input, [new("payment_id", "required|string|max:255")], locale.Value, http.RequestAborted);
        var result = await mediator.Send(new ConfirmInstallment(gateway, PhpInput.Text(input.Value("payment_id")), user.Id), http.RequestAborted);
        switch (result)
        {
            case InstallmentConfirmation.Unknown:
                throw new ModelNotFoundException();
            case InstallmentConfirmation.Pending:
                return Fail("api.orders.payment_not_completed", locale);
            case InstallmentConfirmation.Refused:
                return Fail("api.messages.something_went_wrong_please_try_again", locale);
        }

        var view = await mediator.Send(new ShowClientOrder(id, user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", ClientOrderEndpoints.Order(view, ProviderProductEndpoints.Root(http), locale.Value, disk)), ("status", "success"),
            ("message", T("api.orders.paid_successfully", locale))));
    }

    /// <summary>Decision 5: the gateway's credential must be present; the body only names which payment to re-read.</summary>
    private static async Task<IResult> WebhookAsync(string gateway, HttpContext http, IMediator mediator, IEnumerable<IInstallmentGateway> gateways, RequestLocale locale)
    {
        var request = http.Request;
        var authorized = gateways.First(g => g.Name == gateway).WebhookAuthorized(
            name => request.Headers.TryGetValue(name, out var value) ? value.ToString() : null,
            name => request.Query.TryGetValue(name, out var value) ? value.ToString() : null);

        // The input middleware has already read the JSON body; it is re-encoded from the parsed input.
        var body = PhpJson.Serialize(http.LaravelInput().All);
        return await mediator.Send(new ReceiveInstallmentWebhook(gateway, authorized, body), http.RequestAborted)
            ? new PhpJsonResult(Php.Obj(("status", "success")))
            : LaravelErrors.Unauthenticated(locale.Value);
    }
}
