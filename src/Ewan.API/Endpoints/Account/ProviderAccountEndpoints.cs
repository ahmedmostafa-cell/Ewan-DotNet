using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Auth;
using Ewan.Application.Features.Account;
using Ewan.Application.Features.Auth;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Account;

/// <summary>S-029: origin/release <c>Api/Provider/User/UserController</c> (11 routes, all <c>auth:api</c>).</summary>
public static class ProviderAccountEndpoints
{
    public static IEndpointRouteBuilder MapProviderAccount(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        api.MapPost("/api/provider/update_lang", UpdateLang);
        api.MapPost("/api/provider/is_allow_notification", ToggleNotifications);
        api.MapDelete("/api/provider/delete_my_account", DeleteAccount);
        api.MapGet("/api/provider/count_of_values", CountValues);
        api.MapGet("/api/provider/profile", Profile);
        api.MapPost("/api/provider/profile", UpdateProfile);
        api.MapPost("/api/provider/edit_password", EditPassword);
        api.MapPost("/api/provider/add_phone", AddPhone);
        api.MapPost("/api/provider/verify_phone", VerifyPhone);
        api.MapGet("/api/provider/provider_data", Store);
        api.MapPost("/api/provider/provider_data", UpdateStore);
        return routes;
    }

    private static async Task<IResult> UpdateLang(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new UpdateClientLocale(user.Id, Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T("api.messages.edited_successfully", locale)));
    }

    private static async Task<IResult> ToggleNotifications(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var allowed = await mediator.Send(new ToggleClientNotifications(user.Id), http.RequestAborted);
        return Json(("data", Php.Obj(("is_allow_notification", allowed))), ("status", "success"), ("message", T("api.messages.edited_successfully", locale)));
    }

    /// <summary>S-027 decision 1 applies: the account is soft-deleted and its devices removed (Laravel hard-deletes).</summary>
    private static async Task<IResult> DeleteAccount(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new DeleteClientAccount(user.Id), http.RequestAborted);
        return Json(("data", null), ("status", "success"), ("message", T("api.messages.deleted_successfully", locale)));
    }

    private static async Task<IResult> CountValues(HttpContext http, IMediator mediator, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var (notifications, orders) = await mediator.Send(new ProviderCounts(user.Id), http.RequestAborted);
        return Json(("status", "success"), ("data", Php.Obj(("count_of_notification", notifications), ("count_of_new_orders", orders))), ("message", ""));
    }

    private static async Task<IResult> Profile(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        return await UserJson(user, "", http, mediator, locale, auth, disk);
    }

    private static async Task<IResult> UpdateProfile(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var current = await auth.RequireUserAsync(http.RequestAborted);
        var user = await mediator.Send(new UpdateProviderProfile(current.Id, Input(http), locale.Value), http.RequestAborted);
        return await UserJson(user, T("api.messages.edited_successfully", locale), http, mediator, locale, auth, disk);
    }

    private static async Task<IResult> EditPassword(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new EditClientPassword(user.Id, Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T("api.messages.edited_successfully", locale)));
    }

    private static async Task<IResult> AddPhone(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        return await mediator.Send(new AddClientPhone(user.Id, Input(http), locale.Value, AccountTypes.Provider), http.RequestAborted)
            ? Json(("status", "success"), ("data", null), ("message", T("api.auth.verified_code_send_successfully", locale)))
            : Json(422, ("status", "fail"), ("data", null), ("message", T("api.messages.phone_used_before", locale)));
    }

    private static async Task<IResult> VerifyPhone(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        return await mediator.Send(new VerifyClientPhone(user.Id, Input(http), locale.Value), http.RequestAborted)
            ? Json(("status", "success"), ("data", null), ("message", T("api.auth.code_true_update_your_phone_success", locale)))
            : Json(422, ("status", "fail"), ("data", null), ("message", T("api.auth.code_not_true", locale)));
    }

    /// <summary><c>new ProviderResource($user->provider)</c>: an account without a store fails (500), as in Laravel.</summary>
    private static async Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var store = await mediator.Send(new FindProviderStore(user.Id), http.RequestAborted)
            ?? throw new InvalidOperationException("the account has no store");
        return await StoreJson(user.Id, store, "", http, mediator, locale, disk);
    }

    private static async Task<IResult> UpdateStore(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var input = Input(http);
        await mediator.Send(new UpdateProviderStore(user.Id, input, locale.Value), http.RequestAborted);
        var store = (await mediator.Send(new FindProviderStore(user.Id), http.RequestAborted))!;
        return await StoreJson(user.Id, store, T("api.messages.edited_successfully", locale), http, mediator, locale, disk, input);
    }

    /// <summary>UserResource with a freshly minted token, then <c>status</c> / <c>message</c> (resource additional).</summary>
    private static async Task<IResult> UserJson(User user, string message, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
        Json(("data", await ProviderAuthEndpoints.UserResource(user, auth.Login(user), http, mediator, locale, disk)), ("status", "success"), ("message", message));

    private static async Task<IResult> StoreJson(long userId, ProviderStoreView store, string message, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk,
        LaravelValidationData? sent = null)
    {
        var paying = await mediator.Send(new ProviderArrears(userId), http.RequestAborted);
        var categories = await ProviderAuthEndpoints.Categories(userId, http, mediator, locale, disk);
        return Json(("data", ProviderAuthEndpoints.ProviderResource(store, categories, paying, http, locale, disk, sent)), ("status", "success"), ("message", message));
    }

    private static LaravelValidationData Input(HttpContext http) => new(http.LaravelInput());

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);

    private static PhpJsonResult Json(params (string Key, object? Value)[] fields) => new(Php.Obj(fields));

    private static PhpJsonResult Json(int status, params (string Key, object? Value)[] fields) => new(Php.Obj(fields), status);
}
