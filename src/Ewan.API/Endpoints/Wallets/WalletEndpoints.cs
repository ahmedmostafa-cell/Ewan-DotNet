using System.Globalization;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Orders;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Wallets;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Wallets;

/// <summary>S-049: the client's and the provider's wallet (history, top-up, withdrawal request) and the dashboard's view and adjustments.</summary>
public static class WalletEndpoints
{
    public static IEndpointRouteBuilder MapWallets(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        foreach (var side in new[] { "client", "provider" })
        {
            var provider = side == "provider";
            api.MapGet($"/api/{side}/wallet_transations", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
                HistoryAsync(true, provider, http, mediator, locale, auth, disk));
            api.MapGet($"/api/{side}/all_transations", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
                HistoryAsync(false, provider, http, mediator, locale, auth, disk));
            api.MapPost($"/api/{side}/charge", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
                Charge(provider, http, mediator, locale, auth, disk));
            api.MapPost($"/api/{side}/charge/check", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth) =>
                CheckChargeAsync(provider, http, mediator, locale, auth));
            api.MapPost($"/api/{side}/withdrawals", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
                INotificationWriter notifications) => WithdrawAsync(provider, http, mediator, locale, auth, disk, notifications));
            api.MapGet($"/api/{side}/withdrawals", MyWithdrawalsAsync);
        }

        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/transactions/{user_id}", UserWallet);
        dashboard.MapPost("/api/dashboard/charge/{user_id}", Adjust);
        return routes;
    }

    /// <summary>
    /// <c>wallet_transations</c> / <c>all_transations</c>. G-05 decision 1 (D14): on the provider routes a sent <c>page</c> opts in
    /// to Laravel's paginated shape (<c>links</c>, <c>meta</c>) with the same other keys; the client routes (the mobile app) and
    /// requests without <c>page</c> are unchanged.
    /// </summary>
    private static async Task<IResult> HistoryAsync(bool latest, bool provider, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth,
        IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var input = http.LaravelInput();
        int? page = provider && input.Has("page") ? LaravelPaginator.CurrentPage(input.Get("page")) : null;
        var history = await mediator.Send(new ListWalletTransactions(user.Id, latest, page), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var items = history.Transactions.Select(t => (object?)Movement(t, user, root, locale.Value, disk)).ToList();
        PhpMap WithBalance(PhpMap body)
        {
            if (latest)
            {
                body.Set("balance", (double)history.Balance);
                body.Set("currency", T("api.messages.EGP", locale));
            }

            return body;
        }

        return new PhpJsonResult(page is { } current
            ? LaravelPaginator.ResourceCollection(items, history.Total, WalletHandlers.PerPage, current, PageUrl.Of(http), locale.Value,
                WithBalance(Php.Obj(("status", "success"), ("message", ""))))
            : WithBalance(Php.Obj(("status", "success"), ("message", ""), ("data", Php.List(items)))));
    }

    private static async Task<IResult> Charge(bool provider, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var movement = await mediator.Send(new ChargeWallet(new LaravelValidationData(http.LaravelInput()), user.Id, provider, locale.Value), http.RequestAborted);
        return movement is null
            ? new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", T("api.messages.something_went_wrong_please_try_again", locale))),
                StatusCodes.Status422UnprocessableEntity)
            : new PhpJsonResult(Php.Obj(("status", "success"), ("message", T("api.messages.charge_wallet_successfully", locale)),
                ("data", Movement(movement, user, ProviderProductEndpoints.Root(http), locale.Value, disk))));
    }

    /// <summary>
    /// Q-04 (QC F129, approved addition): the top-up limits before the app opens Tap's payment sheet. 200 with the limits, or
    /// <c>charge</c>'s own 422 for the amount.
    /// </summary>
    private static async Task<IResult> CheckChargeAsync(bool provider, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        var limits = await mediator.Send(new CheckCharge(new LaravelValidationData(http.LaravelInput()), provider, locale.Value), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("message", ""),
            ("data", Php.Obj(("min_charge", (double)limits.Min), ("max_charge", (double)limits.Max)))));
    }

    private static async Task<IResult> WithdrawAsync(bool provider, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk,
        INotificationWriter notifications)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new RequestWithdrawal(new LaravelValidationData(http.LaravelInput()), user.Id, provider, locale.Value), http.RequestAborted);
        if (outcome.Created is not { } created)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("message", T(outcome.Refusal!, locale)), ("data", null)), StatusCodes.Status422UnprocessableEntity);
        }

        // Every request tells every staff account (ManagementNotification); F-05 decision 8 adds the provider's (F228).
        var root = ProviderProductEndpoints.Root(http);
        var sender = ClientOrderEndpoints.StaffSender(user, root, disk);
        PhpMap Text() => Php.Obj(("ar", Pending(created.Id, "ar")), ("en", Pending(created.Id, "en")));
        var staff = PhpJson.Serialize(Php.Obj(("sender_data", sender), ("notify_type", "withdrawal"), ("notify_id", created.Id), ("title", Text()), ("body", Text())));
        foreach (var staffId in outcome.StaffIds)
        {
            await notifications.WriteAsync(@"App\Notifications\ManagementNotification", (ulong)staffId, staff, http.RequestAborted);
        }

        return new PhpJsonResult(Php.Obj(("status", "success"), ("message", T("api.messages.wait_withdrawal", locale)), ("data", null)));
    }

    /// <summary>F-05 decision 6 (F206): the signed-in account's own withdrawal requests.</summary>
    private static async Task<IResult> MyWithdrawalsAsync(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var page = await mediator.Send(new MyWithdrawals(user.Id, LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(v => (object?)Php.Obj(
                ("id", v.Withdrawal.Id),
                ("amount", (double)v.Withdrawal.Amount),
                ("status", v.Withdrawal.Status),
                ("status_trans", T(WithdrawalStatusKey(v.Withdrawal.Status), locale)),
                ("rejected_reason", v.Withdrawal.Note),
                ("created_at", CountryResources.Date(v.Withdrawal.CreatedAt)))).ToList(),
            page.Total, WithdrawalHandlers.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static string WithdrawalStatusKey(string status) => status switch
    {
        "accepted" => "dashboard.messages.withdrawal_accepted",
        "rejected" => "dashboard.messages.withdrawal_rejected",
        _ => "dashboard.messages.withdrawal_pending",
    };

    private static async Task<IResult> UserWallet(string user_id, HttpContext http, IMediator mediator, LaravelAuth auth)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        var page = LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"));
        var history = await mediator.Send(new ShowUserWallet(user_id, page), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(
            ("status", "success"),
            ("data", Php.Obj(("balance", (double)history.Balance), ("transactions", Php.List(history.Transactions.Select(t => (object?)DashboardMovement(t)))))),
            ("message", "")));
    }

    private static async Task<IResult> Adjust(string user_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var staff = await auth.RequireUserAsync(http.RequestAborted);
        var done = await mediator.Send(new AdjustWallet(user_id, new LaravelValidationData(http.LaravelInput()), staff.Id, locale.Value), http.RequestAborted);
        return done.InsufficientBalance
            ? new PhpJsonResult(Php.Obj(("data", null), ("status", "fail"), ("message", T("dashboard.messages.user_wallet_less_than_requested_amount", locale))),
                StatusCodes.Status422UnprocessableEntity)
            : new PhpJsonResult(Php.Obj(("data", null), ("status", "success"), ("message", LaravelTranslator.Default.Get("dashboard.wallet." + done.Type, locale.Value,
                new Dictionary<string, string> { ["amount"] = done.Amount }))));
    }

    /// <summary>Client / provider <c>WalletTransactionResource</c>; <c>object</c> is the token user (<c>General/SimpleUserResource</c>), as Laravel's accessor.</summary>
    private static PhpMap Movement(WalletTransaction t, User viewer, string root, string locale, IPublicDisk disk)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t.CreatedAt, DateTimeKind.Utc), LaravelDates.Riyadh);
        return Php.Obj(
            ("id", t.Id),
            ("balance_before", (double)Math.Round(t.BalanceBefore, 2, MidpointRounding.AwayFromZero)),
            ("balance_after", (double)Math.Round(t.BalanceAfter, 2, MidpointRounding.AwayFromZero)),
            ("amount", (double)t.Amount),
            ("type", t.Type),
            ("order", OrderRef(t)),
            ("object", Php.Obj(("key", "user"), ("key_data", Php.Obj(
                ("id", viewer.Id),
                ("full_name", viewer.FullName),
                ("phone_code", CountryResources.Nullable(viewer.PhoneCode)),
                ("phone", CountryResources.Nullable(viewer.Phone)),
                ("avatar", ClientOrderEndpoints.Avatar(viewer, root, disk)))))),
            ("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale)),
            ("create_at", LaravelDates.Format(local, "Y-m-d")),
            ("create_time", LaravelDates.Format(local, "H:i a")));
    }

    /// <summary>Dashboard <c>WalletTransactionResource</c>.</summary>
    private static PhpMap DashboardMovement(WalletTransaction t) => Php.Obj(
        ("id", t.Id),
        ("balance_before", (double)t.BalanceBefore),
        ("balance_after", (double)t.BalanceAfter),
        ("amount", (double)t.Amount),
        ("type", t.Type),
        ("bank_data", t.BankData),
        ("order", OrderRef(t)),
        ("transaction_id", t.TransactionId),
        ("create_at", CountryResources.Date(t.CreatedAt)));

    /// <summary>The order a movement belongs to (<c>wallet_transactions.order_id</c>, e.g. a return credit), or null; Laravel printed null always (G-09 decision 2).</summary>
    private static PhpMap? OrderRef(WalletTransaction t) => t.OrderId is { } id ? Php.Obj(("id", id)) : null;

    private static string Pending(long id, string locale) =>
        LaravelTranslator.Default.Get("dashboard.wallet.pending", locale, new Dictionary<string, string> { ["order_id"] = id.ToString(CultureInfo.InvariantCulture) });

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);
}
