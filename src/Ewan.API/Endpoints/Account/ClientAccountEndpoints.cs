using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Errors;
using Ewan.Application.Features.Account;
using Ewan.Application.Features.Countries;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Account;

/// <summary>
/// S-027: <c>Api/Client/User/UserController</c> + <c>Api/Client/Address/AddressController</c> (all <c>auth:api</c>), and
/// the approved addition <c>contributor/fcm_update</c> (Q-03, QC F122; <c>docs/architecture/approved-route-additions.md</c>).
/// </summary>
public static class ClientAccountEndpoints
{
    public static IEndpointRouteBuilder MapClientAccount(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        api.MapPost("/api/client/update_lang", UpdateLang);
        api.MapPost("/api/client/is_allow_notification", ToggleNotifications);
        api.MapDelete("/api/client/delete_my_account", DeleteAccount);
        api.MapGet("/api/client/profile", Profile);
        api.MapPost("/api/client/profile", UpdateProfile);
        api.MapPost("/api/client/edit_password", EditPassword);
        api.MapPost("/api/client/add_phone", AddPhone);
        api.MapPost("/api/client/verify_phone", VerifyPhone);
        api.MapGet("/api/client/count_of_values", CountValues);
        api.MapGet("/api/client/addresses", Addresses);
        api.MapPost("/api/client/addresses", StoreAddress);
        api.MapGet("/api/client/addresses/{address}", ShowAddress);
        api.MapMethods("/api/client/addresses/{address}", ["PUT", "PATCH"], UpdateAddress);
        api.MapDelete("/api/client/addresses/{address}", DeleteAddress);
        api.MapPost("/api/client/addresses/{address_id}/is_default", SetDefault);
        api.MapPost("/api/contributor/fcm_update", UpdateDeviceToken);
        return routes;
    }

    private static async Task<IResult> UpdateLang(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new UpdateClientLocale(user.Id, Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", T("api.messages.edited_successfully", locale)));
    }

    /// <summary>Analysis 10 FN-2: the device token is recorded for the signed-in account; the app reads only the 200.</summary>
    private static async Task<IResult> UpdateDeviceToken(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new UpdateDeviceToken(user.Id, Input(http), locale.Value), http.RequestAborted);
        return Json(("status", "success"), ("data", null), ("message", ""));
    }

    private static async Task<IResult> ToggleNotifications(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var allowed = await mediator.Send(new ToggleClientNotifications(user.Id), http.RequestAborted);
        return Json(("data", Php.Obj(("is_allow_notification", allowed))), ("status", "success"), ("message", T("api.messages.edited_successfully", locale)));
    }

    private static async Task<IResult> DeleteAccount(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new DeleteClientAccount(user.Id), http.RequestAborted);
        return Json(("data", null), ("status", "success"), ("message", T("api.messages.deleted_successfully", locale)));
    }

    private static async Task<IResult> Profile(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var token = auth.Login(user);
        return Json(("data", await UserResource(user, token, http, mediator, locale, disk)), ("status", "success"), ("message", ""));
    }

    private static async Task<IResult> UpdateProfile(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var current = await auth.RequireUserAsync(http.RequestAborted);
        var user = await mediator.Send(new UpdateClientProfile(current.Id, Input(http), locale.Value), http.RequestAborted);
        if (user is null)
        {
            return Json(422, ("status", "fail"), ("data", null), ("message", T("api.messages.something_went_wrong_please_try_again", locale)));
        }

        var token = auth.Login(user);
        return Json(("data", await UserResource(user, token, http, mediator, locale, disk)), ("status", "success"), ("message", T("api.messages.edited_successfully", locale)));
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
        return await mediator.Send(new AddClientPhone(user.Id, Input(http), locale.Value), http.RequestAborted)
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

    private static async Task<IResult> CountValues(HttpContext http, IMediator mediator, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var (cart, notifications) = await mediator.Send(new ClientCounts(user.Id), http.RequestAborted);
        return Json(("status", "success"), ("data", Php.Obj(("count_of_cart", cart), ("count_of_notification", notifications))), ("message", ""));
    }

    private static async Task<IResult> Addresses(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var list = await mediator.Send(new ClientAddresses(user.Id), http.RequestAborted);
        return Json(("data", Php.List(list.Select(a => (object?)Address(a, http, locale, disk)))), ("status", "success"), ("message", ""));
    }

    private static async Task<IResult> StoreAddress(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
        await SaveAddress(null, http, mediator, locale, auth, disk);

    private static async Task<IResult> UpdateAddress(string address, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
        await SaveAddress(Id(address), http, mediator, locale, auth, disk);

    private static async Task<IResult> SaveAddress(long? id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var saved = await mediator.Send(new SaveClientAddress(user.Id, id, Input(http), locale.Value), http.RequestAborted);
        return saved is null
            ? Json(422, ("status", "fail"), ("data", null), ("message", T("api.messages.something_went_wrong_please_try_again", locale)))
            : Json(("data", Address(saved, http, locale, disk)), ("status", "success"),
                ("message", T(id is null ? "api.messages.added_successfully" : "api.messages.edited_successfully", locale)));
    }

    private static async Task<IResult> ShowAddress(string address, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new FindClientAddress(user.Id, Id(address)), http.RequestAborted);
        return Json(("data", Address(view, http, locale, disk)), ("status", "success"), ("message", ""));
    }

    private static async Task<IResult> DeleteAddress(string address, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var list = await mediator.Send(new DeleteClientAddress(user.Id, Id(address)), http.RequestAborted);
        return Json(("data", Php.List(list.Select(a => (object?)Address(a, http, locale, disk)))), ("status", "success"), ("message", T("api.messages.deleted_successfully", locale)));
    }

    private static async Task<IResult> SetDefault(string address_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new SetDefaultClientAddress(user.Id, Id(address_id), Input(http), locale.Value), http.RequestAborted);
        return Json(("data", Address(view, http, locale, disk)), ("status", "success"), ("message", T("api.messages.edited_successfully", locale)));
    }

    /// <summary><c>Api/Client/User/UserResource</c>: SimpleUser's head, then the profile's raw coordinates and description.</summary>
    internal static async Task<PhpMap> UserResource(User user, string token, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var map = await Auth.ClientAuthEndpoints.UserHead(user, http, mediator, locale, disk);
        map.Set("lat", user.Lat);
        map.Set("lng", user.Lng);
        map.Set("location_description", user.LocationDescription);
        map.Set("token", token);
        return map;
    }

    /// <summary>
    /// <c>AddressResource</c>: nested country/city resources print null when missing; <c>lat</c>/<c>lng</c> are null when 0
    /// (<c>!= null</c> is loose); <c>desc</c> is always null (no column).
    /// </summary>
    private static PhpMap Address(AddressView view, HttpContext http, RequestLocale locale, IPublicDisk disk) =>
        Address(view, http.Request.Scheme + "://" + http.Request.Host.ToUriComponent(), locale.Value, disk);

    internal static PhpMap Address(AddressView view, string root, string locale, IPublicDisk disk)
    {
        var a = view.Address;
        return Php.Obj(
            ("id", a.Id),
            ("name", CountryResources.Nullable(a.Name)),
            ("full_name", CountryResources.Nullable(a.FullName)),
            ("phone_code", CountryResources.Nullable(a.PhoneCode)),
            ("phone", CountryResources.Nullable(a.Phone)),
            ("country", view.Country is { } country ? CountryResources.App(country, locale, root, disk) : null),
            ("city", view.CityNames is { } names ? Php.Obj(("id", a.CityId), ("name", names.GetValueOrDefault(locale) ?? "")) : null),
            ("lat", view.Lat is { } lat && lat != 0 ? lat : null),
            ("lng", view.Lng is { } lng && lng != 0 ? lng : null),
            ("location_description", CountryResources.Nullable(a.LocationDescription)),
            ("desc", null),
            ("postal_code", CountryResources.Nullable(a.PostalCode)),
            ("is_default", a.IsDefault));
    }

    /// <summary>Route ids as <c>where('id', $id)</c> sees them: a non-numeric id matches no row (404).</summary>
    private static long Id(string value) => long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)
        ? id
        : throw new ModelNotFoundException();

    private static LaravelValidationData Input(HttpContext http) => new(http.LaravelInput());

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);

    private static PhpJsonResult Json(params (string Key, object? Value)[] fields) => new(Php.Obj(fields));

    private static PhpJsonResult Json(int status, params (string Key, object? Value)[] fields) => new(Php.Obj(fields), status);
}
