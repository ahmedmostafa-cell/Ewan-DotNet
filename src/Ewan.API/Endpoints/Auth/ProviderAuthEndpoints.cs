using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Categories;
using Ewan.Application.Identity;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.API.Endpoints.Auth;

/// <summary>S-028: origin/release <c>Api/Provider/Auth/AuthController</c> (10 routes) and the provider user resources.</summary>
public static class ProviderAuthEndpoints
{
    public static IEndpointRouteBuilder MapProviderAuth(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi();
        api.MapPost("/api/provider/first_step_for_register", Register);
        api.MapPost("/api/provider/edit_number", EditNumber);
        api.MapPost("/api/provider/verify", Verify);
        api.MapPost("/api/provider/resend_code", ResendCode);
        api.MapPost("/api/provider/login", Login);
        api.MapPost("/api/provider/forgot_password", ForgotPassword);
        api.MapPost("/api/provider/check_code", CheckCode);
        api.MapPost("/api/provider/reset_password", ResetPassword);
        api.MapPost("/api/provider/second_step_for_register", SecondStep).RequireLaravelAuth();
        api.MapPost("/api/provider/logout", Logout).RequireLaravelAuth().AllowRefusedAccount();
        return routes;
    }

    private static async Task<IResult> Register(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var code = await mediator.Send(new RegisterProvider(Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T("api.auth.success_sign_up", locale)), ("dev_message", Shown(http, code)));
    }

    private static async Task<IResult> EditNumber(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var devMessage = await mediator.Send(new EditProviderNumber(Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T("api.auth.change_number_successfully", locale)), ("dev_message", Shown(http, devMessage)));
    }

    private static async Task<IResult> Verify(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await mediator.Send(new VerifyProvider(Input(http), locale.Value), http.RequestAborted);
        var token = auth.Login(user);

        // fromUser() does not authenticate the request: the resource sees no auth user.
        return Json(("status", "success"), ("message", ""), ("data", await SimpleUser(user, token, http, mediator, locale, disk)));
    }

    private static async Task<IResult> ResendCode(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var devMessage = await mediator.Send(new ResendProviderCode(Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("message", T("api.auth.sent_code_successfully", locale)), ("data", null), ("dev_message", Shown(http, devMessage)));
    }

    private static async Task<IResult> SecondStep(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var current = await auth.RequireUserAsync(http.RequestAborted);
        var user = await mediator.Send(new CompleteProviderRegistration(current.Id, Input(http), locale.Value), http.RequestAborted);
        var token = auth.Login(user);
        return Json(("status", "success"), ("data", await UserResource(user, token, http, mediator, locale, disk)), ("message", T("api.auth.success_sign_up", locale)));
    }

    private static async Task<IResult> Login(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var outcome = await mediator.Send(new LoginProvider(Input(http), locale.Value), http.RequestAborted);
        var user = outcome.User;
        switch (outcome.Result)
        {
            case ProviderLoginResult.Failed:
                return Json(402, ("status", "fail"), ("data", null), ("message", T("api.auth.failed", locale)));
            case ProviderLoginResult.NotVerified:
                return Json(403, ("status", "fail"), ("data", null), ("message", T("api.auth.account_is_not_activated", locale)), ("is_active", user!.IsActive),
                    ("is_ban", user.IsBanned), ("is_verify", false), ("dev_message", Shown(http, outcome.Code)));
            case ProviderLoginResult.Incomplete:
                // The session stays logged in: the token is what the app sends to second_step_for_register.
                return Json(403, ("status", "fail"), ("data", null), ("message", T("api.auth.complete_your_register", locale)), ("is_active", user!.IsActive),
                    ("is_ban", user.IsBanned), ("token", auth.Login(user)), ("register_complete_step", (long)outcome.Step));
            case ProviderLoginResult.Refused:
                return AccountStandingAnswer.For(outcome.Refusal!.Value, user!, locale.Value);
            case ProviderLoginResult.Staff:
                return Json(("status", "fail"), ("data", null), ("message", T("api.auth.Trying_to_sign_up_for_admin_account", locale)));
            case ProviderLoginResult.NotProvider:
                // Q-02 (QC F201): the shape of the staff answer, which the portal's login form shows as a message.
                return Json(("status", "fail"), ("data", null), ("message", T("api.auth.not_provider_account", locale)));
            default:
                var token = auth.Login(user!);
                return Json(("data", await UserResource(user!, token, http, mediator, locale, disk)), ("status", "success"), ("message", ""));
        }
    }

    private static async Task<IResult> ForgotPassword(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var code = await mediator.Send(new ForgotProviderPassword(Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("message", T("api.auth.sent_code_successfully", locale)), ("data", Php.Obj(("code", Shown(http, code)))));
    }

    private static async Task<IResult> CheckCode(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var (key, isActive) = await mediator.Send(new CheckProviderCode(Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T(key, locale)), ("is_active", isActive));
    }

    private static async Task<IResult> ResetPassword(HttpContext http, IMediator mediator, RequestLocale locale) =>
        await mediator.Send(new ResetProviderPassword(Input(http), locale.Value), http.RequestAborted)
            ? Json(("status", "success"), ("data", null), ("message", T("api.auth.success_change_password", locale)))
            : Json(422, ("status", "fail"), ("message", T("api.messages.please_try_new_password", locale)), ("data", null));

    private static async Task<IResult> Logout(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new LogoutProvider(user.Id, Input(http), locale.Value), http.RequestAborted);
        await auth.LogoutAsync(http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T("api.auth.signed_out_successfully", locale)));
    }

    /// <summary>
    /// <c>Api/Provider/User/SimpleUserResource</c> as verify prints it: the shared head, <c>is_pay_his_arrears</c> (false:
    /// <c>fromUser()</c> authenticates nobody), then the token.
    /// </summary>
    private static async Task<PhpMap> SimpleUser(User user, string token, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var map = await ClientAuthEndpoints.UserHead(user, http, mediator, locale, disk);
        map.Set("is_pay_his_arrears", await mediator.Send(new ProviderArrears(null), http.RequestAborted));
        map.Set("token", token);
        return map;
    }

    /// <summary>
    /// <c>Api/Provider/User/UserResource</c> for the authenticated account (login, second step, profile): head, token,
    /// <c>is_pay_his_arrears</c>, <c>is_allow_notification</c>, its main categories (ProviderCategoryResource) and its store
    /// (ProviderResource, null without one).
    /// </summary>
    internal static async Task<PhpMap> UserResource(User user, string token, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var map = await ClientAuthEndpoints.UserHead(user, http, mediator, locale, disk);
        map.Set("token", token);
        var paying = await mediator.Send(new ProviderArrears(user.Id), http.RequestAborted);
        var categories = await Categories(user.Id, http, mediator, locale, disk);
        map.Set("is_pay_his_arrears", paying);
        map.Set("is_allow_notification", user.IsAllowNotification);
        map.Set("categories", categories);
        var store = await mediator.Send(new FindProviderStore(user.Id), http.RequestAborted);
        map.Set("provider_data", store is null ? null : ProviderResource(store, categories, paying, http, locale, disk));
        return map;
    }

    /// <summary>
    /// <c>Api/Provider/User/ProviderResource</c>: country/city/district resources print null when missing; <c>lat</c>/<c>lng</c>
    /// raw; <c>categories</c> and <c>is_pay_his_arrears</c> are the auth user's, like UserResource's. Laravel serialises the
    /// in-memory model after <c>$provider-&gt;update($validated)</c> (POST provider_data), so a coordinate in
    /// <paramref name="sent"/> prints as it was sent (a string stays a string, unrounded).
    /// </summary>
    internal static PhpMap ProviderResource(ProviderStoreView view, PhpMap categories, bool paying, HttpContext http, RequestLocale locale, IPublicDisk disk,
        IValidationData? sent = null)
    {
        var root = Root(http);
        var p = view.Provider;
        return Php.Obj(
            ("id", p.Id),
            ("user_id", p.UserId),
            ("store_name", CountryResources.Nullable(p.StoreName)),
            ("image", ClientCatalogEndpoints.StoreImage(p, root, disk)),
            ("email", CountryResources.Nullable(p.Email)),
            ("phone_code", CountryResources.Nullable(p.PhoneCode)),
            ("phone", CountryResources.Nullable(p.Phone)),
            ("country", view.Country is { } country ? CountryResources.App(country, locale.Value, root, disk) : null),
            ("city", view.CityNames is { } city ? Php.Obj(("id", p.CityId), ("name", city.GetValueOrDefault(locale.Value) ?? "")) : null),
            ("district", view.DistrictNames is { } district ? Php.Obj(("id", p.DistrictId), ("name", district.GetValueOrDefault(locale.Value) ?? "")) : null),
            ("location_instruction", CountryResources.Nullable(p.LocationInstruction)),
            ("lat", sent?.Has("lat") == true ? sent.Value("lat") : (double?)p.Lat),
            ("lng", sent?.Has("lng") == true ? sent.Value("lng") : (double?)p.Lng),
            ("location_description", CountryResources.Nullable(p.LocationDescription)),
            ("categories", categories),
            ("is_open", p.IsOpen),
            ("is_pay_his_arrears", paying));
    }

    /// <summary><c>provider_categories</c> of the auth user through ProviderCategoryResource.</summary>
    internal static async Task<PhpMap> Categories(long authUserId, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var links = await mediator.Send(new ProviderLinks(authUserId), http.RequestAborted);
        return Php.List(links.Mains.Select(m => (object?)CategoryEndpoints.App(links.Catalog, m, locale.Value, Root(http), disk, links.Subs)));
    }

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();

    private static LaravelValidationData Input(HttpContext http) => new(http.LaravelInput());

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);

    private static PhpJsonResult Json(params (string Key, object? Value)[] fields) => new(Php.Obj(fields));

    private static PhpJsonResult Json(int status, params (string Key, object? Value)[] fields) => new(Php.Obj(fields), status);

    /// <summary>Q-05 (E5): a code is printed only when <c>Otp:ExposeCodes</c> is on (the key stays, null otherwise).</summary>
    private static object? Shown(HttpContext http, object? code) => http.RequestServices.GetRequiredService<OtpCodes>().Shown(code);
}
