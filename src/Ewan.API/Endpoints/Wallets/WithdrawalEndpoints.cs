using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Errors;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Wallets;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Wallets;

/// <summary>S-050: the dashboard's withdrawal requests (list, show, accept / reject).</summary>
public static class WithdrawalEndpoints
{
    public static IEndpointRouteBuilder MapWithdrawals(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/withdrawals", Index);
        dashboard.MapGet("/api/dashboard/withdrawals/{withdrawal}", Show);
        dashboard.MapPost("/api/dashboard/change_status/{Withdrawal_request_id}", Decide);

        // Decision 2: apiResource routes whose controller methods do not exist (Laravel's BadMethodCallException).
        dashboard.MapPost("/api/dashboard/withdrawals", (HttpContext http, LaravelAuth auth) => Missing(http, auth));
        dashboard.MapMethods("/api/dashboard/withdrawals/{withdrawal}", ["PUT", "PATCH", "DELETE"], (string withdrawal, HttpContext http, LaravelAuth auth) => Missing(http, auth));
        return routes;
    }

    private static async Task<IResult> Missing(HttpContext http, LaravelAuth auth)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        return LaravelErrors.ServerError();
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        var input = http.LaravelInput();
        var status = input.Get("status") is { } value ? PhpInput.Text(value) : null;
        var page = await mediator.Send(new ListWithdrawals(status, LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var data = page.Items.Select(w => (object?)Resource(w, locale.Value, root, disk)).ToList();
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(data, page.Total, WithdrawalHandlers.PerPage, page.Page, PageUrl.Of(http), locale.Value,
            Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> Show(string withdrawal, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new ShowWithdrawal(withdrawal), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Resource(view, locale.Value, ProviderProductEndpoints.Root(http), disk)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Decide(string Withdrawal_request_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth,
        INotificationWriter notifications, IPushNotifier push)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var decision = await mediator.Send(new DecideWithdrawal(Withdrawal_request_id, new LaravelValidationData(http.LaravelInput()), staff.Id, locale.Value), http.RequestAborted);
        if (decision.Failed)
        {
            // Laravel's catch answers with the key "messages" (decision 4).
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", T("dashboard.messages.something_went_wrong_please_try_again", locale))),
                StatusCodes.Status422UnprocessableEntity);
        }

        if (decision.InsufficientBalance)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", T("dashboard.messages.user_wallet_less_than_requested_amount", locale))),
                StatusCodes.Status422UnprocessableEntity);
        }

        await NotifyRequesterAsync(decision, notifications, push, http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", null), ("status", "success"), ("message", T("dashboard.wallet." + decision.Status, locale))));
    }

    /// <summary>F-05 decision 7 (F207): the requester is told of the decision (database notification + push in its locale).</summary>
    private static async Task NotifyRequesterAsync(WithdrawalDecision decision, INotificationWriter notifications, IPushNotifier push, CancellationToken cancellationToken)
    {
        var w = decision.Decided!;
        string Title(string locale) => LaravelTranslator.Default.Get(decision.Status == "accepted" ? "dashboard.wallet.accepted" : "dashboard.wallet.rejected", locale);
        string Body(string locale) => w.Note is { } reason ? Title(locale) + ": " + reason : Title(locale);
        var data = Php.Obj(("title", Php.Obj(("ar", Title("ar")), ("en", Title("en")))), ("body", Php.Obj(("ar", Body("ar")), ("en", Body("en")))),
            ("notify_type", "withdrawal"), ("notify_status", decision.Status), ("notify_id", w.Id));
        await notifications.WriteAsync(@"App\Notifications\WithdrawalStatusNotification", (ulong)w.UserId, PhpJson.Serialize(data), cancellationToken);
        await push.PushAsync(Title(decision.RequesterLocale), Body(decision.RequesterLocale), [(ulong)w.UserId], PushData.Of("withdrawal", decision.Status, w.Id), cancellationToken);
    }

    /// <summary>Dashboard <c>WithdrawalResource</c>.</summary>
    private static PhpMap Resource(WithdrawalView view, string locale, string root, IPublicDisk disk)
    {
        var (w, bank) = (view.Withdrawal, view.Bank);
        return Php.Obj(
            ("id", w.Id),
            ("bank_name", bank.BankName),
            ("branch", bank.Branch),
            ("account_number", bank.AccountNumber),
            ("iban", bank.Iban),
            ("city", bank.City),
            ("status", w.Status),
            ("amount", (double)w.Amount),
            ("currency", w.Currency),
            ("rejected_reason", CountryResources.Nullable(w.Note)),
            ("client", view.Client is { } client ? CategoryEndpoints.SimpleUser(client, locale, root, disk) : null),
            ("created_at", CountryResources.Date(w.CreatedAt)));
    }

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);
}
