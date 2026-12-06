using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Countries;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Auth;

/// <summary>S-026: <c>Api/Client/Auth/AuthController</c> — hand-built <c>response()-&gt;json</c> bodies, field order as Laravel's.</summary>
public static class ClientAuthEndpoints
{
    public static IEndpointRouteBuilder MapClientAuth(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi();
        api.MapPost("/api/client/register", Register);
        api.MapPost("/api/client/edit_number", EditNumber);
        api.MapPost("/api/client/verify", Verify);
        api.MapPost("/api/client/resend_code", ResendCode);
        api.MapPost("/api/client/login", Login);
        api.MapPost("/api/client/forgot_password", ForgotPassword);
        api.MapPost("/api/client/check_code", CheckCode);
        api.MapPost("/api/client/reset_password", ResetPassword);
        api.MapPost("/api/client/logout", Logout).RequireLaravelAuth();
        return routes;
    }

    private static async Task<IResult> Register(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var code = await mediator.Send(new RegisterClient(Input(http), locale.Value), http.RequestAborted);
        return code is { } value
            ? Json(("status", "success"), ("data", null), ("message", T("api.auth.success_sign_up", locale)), ("dev_message", value))
            : Json(422, ("status", "fail"), ("data", null), ("message", T("api.auth.not_registered_try_again", locale)));
    }

    private static async Task<IResult> EditNumber(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var (ok, devMessage) = await mediator.Send(new EditClientNumber(Input(http), locale.Value), http.RequestAborted);
        return ok
            ? Json(("status", "success"), ("data", null), ("message", T("api.auth.change_number_successfully", locale)), ("dev_message", devMessage))
            : Json(422, ("status", "fail"), ("data", null), ("message", T("api.auth.not_registered_try_again", locale)));
    }

    private static async Task<IResult> Verify(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await mediator.Send(new VerifyClient(Input(http), locale.Value), http.RequestAborted);
        var token = auth.Login(user);
        return Json(("status", "success"), ("message", ""), ("data", await SimpleUser(user, token, http, mediator, locale, disk)));
    }

    private static async Task<IResult> ResendCode(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var (ok, devMessage) = await mediator.Send(new ResendClientCode(Input(http), locale.Value), http.RequestAborted);
        return ok
            ? Json(("status", "success"), ("message", T("api.auth.sent_code_successfully", locale)), ("data", null), ("dev_message", devMessage))
            : Json(422, ("status", "fail"), ("message", T("api.messages.something_went_wrong_please_try_again", locale)), ("data", null));
    }

    private static async Task<IResult> Login(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var outcome = await mediator.Send(new LoginClient(Input(http), locale.Value), http.RequestAborted);
        var user = outcome.User;
        switch (outcome.Result)
        {
            case LoginResult.Failed:
                return Json(402, ("status", "fail"), ("data", null), ("is_active", false), ("is_ban", false), ("message", T("api.auth.failed", locale)));
            case LoginResult.NotClient:
                return Json(403, ("status", "fail"), ("data", null), ("message", T("api.auth.failed", locale)), ("is_active", user!.IsActive), ("is_ban", user.IsBanned));
            case LoginResult.NotVerified:
                return Json(403, ("status", "fail"), ("data", null), ("message", T("api.auth.account_is_not_activated", locale)), ("is_active", user!.IsActive),
                    ("is_ban", user.IsBanned), ("is_verify", false), ("dev_message", outcome.Code));
            case LoginResult.Inactive:
                return Json(403, ("status", "fail"), ("data", null), ("message", T("api.auth.account_is_not_activated", locale)), ("is_active", user!.IsActive), ("is_ban", user.IsBanned));
            case LoginResult.Banned:
                return Json(403, ("status", "fail"), ("data", null),
                    ("message", LaravelTranslator.Default.Get("api.auth.account_banned_by_admin", locale.Value, new Dictionary<string, string> { ["ban_reason"] = user!.BanReason ?? "" })),
                    ("is_active", user.IsActive), ("is_ban", user.IsBanned));
            default:
                var token = auth.Login(user!);
                return Json(("data", await SimpleUser(user!, token, http, mediator, locale, disk)), ("status", "success"), ("message", ""));
        }
    }

    private static async Task<IResult> ForgotPassword(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var code = await mediator.Send(new ForgotClientPassword(Input(http), locale.Value), http.RequestAborted);
        return code is { } value
            ? Json(("status", "success"), ("message", T("api.auth.sent_code_successfully", locale)), ("data", Php.Obj(("code", value))))
            : Json(422, ("status", "fail"), ("message", T("api.messages.something_went_wrong_please_try_again", locale)), ("data", null));
    }

    private static async Task<IResult> CheckCode(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var (key, isActive) = await mediator.Send(new CheckClientCode(Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T(key, locale)), ("is_active", isActive));
    }

    private static async Task<IResult> ResetPassword(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        return await mediator.Send(new ResetClientPassword(Input(http), locale.Value), http.RequestAborted)
            ? Json(("status", "success"), ("data", null), ("message", T("api.auth.success_change_password", locale)))
            : Json(422, ("status", "fail"), ("message", T("api.messages.please_try_new_password", locale)), ("data", null));
    }

    private static async Task<IResult> Logout(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new LogoutClient(user.Id, Input(http), locale.Value), http.RequestAborted);
        await auth.LogoutAsync(http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T("api.auth.signed_out_successfully", locale)));
    }

    /// <summary>
    /// <c>Api/Client/User/SimpleUserResource</c>: the profile's country through the client CountryResource (a soft-deleted
    /// or missing country is a null resource → null); <c>token</c> only when one was minted.
    /// </summary>
    internal static async Task<PhpMap> SimpleUser(User user, string? token, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var map = await UserHead(user, http, mediator, locale, disk);
        if (!string.IsNullOrEmpty(token))
        {
            map.Set("token", token);
        }

        map.Set("is_allow_notification", user.IsAllowNotification);
        return map;
    }

    /// <summary>The fields SimpleUserResource and UserResource share: id … country.</summary>
    internal static async Task<PhpMap> UserHead(User user, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(mediator);
        ArgumentNullException.ThrowIfNull(locale);
        var root = http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
        PhpMap? country = null;
        if (user.CountryId is { } countryId)
        {
            try
            {
                country = CountryResources.App(await mediator.Send(new FindCountry(countryId), http.RequestAborted), locale.Value, root, disk);
            }
            catch (ModelNotFoundException)
            {
                country = null;
            }
        }

        return Php.Obj(
            ("id", user.Id),
            ("full_name", user.FullName ?? ""),
            ("email", CountryResources.Nullable(user.Email)),
            ("phone_code", CountryResources.Nullable(user.PhoneCode)),
            ("phone", CountryResources.Nullable(user.Phone)),
            ("avatar", user.AvatarFile is { } avatar ? disk.Url("images/user/" + avatar, root) : root + "/dashboardAssets/images/backgrounds/avatar.jpg"),
            ("country", country));
    }

    private static LaravelValidationData Input(HttpContext http) => new(http.LaravelInput());

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);

    private static PhpJsonResult Json(params (string Key, object? Value)[] fields) => new(Php.Obj(fields));

    private static PhpJsonResult Json(int status, params (string Key, object? Value)[] fields) => new(Php.Obj(fields), status);
}
