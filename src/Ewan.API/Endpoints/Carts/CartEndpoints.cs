using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Carts;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Products;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Carts;

/// <summary>S-041: the client cart of the token user, else of the guest token (public routes, as Laravel).</summary>
public static class CartEndpoints
{
    public static IEndpointRouteBuilder MapCarts(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi();
        api.MapGet("/api/client/carts", Show);
        api.MapPost("/api/client/carts", Store);
        api.MapDelete("/api/client/carts/{item_id}", DeleteItem);
        api.MapDelete("/api/client/carts", Clear);
        api.MapPut("/api/client/carts/update_count", UpdateCount);
        api.MapPost("/api/client/carts/reorder/{order_id}", Reorder);
        api.MapPost("/api/client/check_coupon", CheckCoupon);
        return routes;
    }

    private static async Task<IResult> Show(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var input = http.LaravelInput();
        var answer = await mediator.Send(new ShowCart(await ViewerAsync(http, auth), input.Get("code"), input.Get("address_id")), http.RequestAborted);
        return Respond(answer, "", http, locale, disk);
    }

    private static async Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.UserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new AddToCart(new LaravelValidationData(http.LaravelInput()), user?.Id, locale.Value), http.RequestAborted);
        return Outcome(outcome, "api.messages.added_successfully", http, locale, disk);
    }

    private static async Task<IResult> UpdateCount(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.UserAsync(http.RequestAborted);
        var outcome = await mediator.Send(new UpdateCartCount(new LaravelValidationData(http.LaravelInput()), user?.Id, locale.Value), http.RequestAborted);
        return Outcome(outcome, "api.messages.added_successfully", http, locale, disk);
    }

    private static async Task<IResult> DeleteItem(string item_id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var answer = await mediator.Send(new DeleteCartItem(item_id, await ViewerAsync(http, auth), http.LaravelInput().Get("address_id")), http.RequestAborted);
        return Respond(answer, LaravelTranslator.Default.Get("api.messages.deleted_successfully", locale.Value), http, locale, disk);
    }

    private static async Task<IResult> Clear(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
        Respond(await mediator.Send(new ClearCart(await ViewerAsync(http, auth)), http.RequestAborted), "", http, locale, disk);

    private static async Task<IResult> Reorder(string order_id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.UserAsync(http.RequestAborted);
        return Outcome(await mediator.Send(new Reorder(order_id, user?.Id), http.RequestAborted), "api.messages.added_successfully", http, locale, disk);
    }

    /// <summary>S-042 <c>check_coupon</c>: the refusal (422), else the cart priced with the coupon.</summary>
    private static async Task<IResult> CheckCoupon(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.UserAsync(http.RequestAborted);
        var check = await mediator.Send(new CheckCoupon(new LaravelValidationData(http.LaravelInput()), user?.Id, locale.Value), http.RequestAborted);
        return check.Refusal is { } refusal
            ? new PhpJsonResult(Php.Obj(("status", "fail"), ("message", LaravelTranslator.Default.Get(refusal, locale.Value)), ("data", null)), StatusCodes.Status422UnprocessableEntity)
            : Respond(check.Answer!, "", http, locale, disk);
    }

    private static async Task<CatalogViewer> ViewerAsync(HttpContext http, LaravelAuth auth) =>
        new((await auth.UserAsync(http.RequestAborted))?.Id, http.LaravelInput().GetString("guest_token"));

    private static PhpJsonResult Outcome(CartOutcome outcome, string message, HttpContext http, RequestLocale locale, IPublicDisk disk) => outcome.Refusal switch
    {
        CartRefusal.NeededQuantity => new PhpJsonResult(Php.Obj(("status", "fail"),
            ("message", LaravelTranslator.Default.Get("api.carts.needed_quantity_does_not_available", locale.Value)), ("data", null)), StatusCodes.Status422UnprocessableEntity),
        CartRefusal.Failed => new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null),
            ("message", LaravelTranslator.Default.Get("api.messages.something_went_wrong_please_try_again", locale.Value))), StatusCodes.Status500InternalServerError),
        _ => Respond(outcome.Answer!, LaravelTranslator.Default.Get(message, locale.Value), http, locale, disk),
    };

    /// <summary><c>cartResponse</c>: CartResource and the priced figures, or the empty cart (decision 1).</summary>
    private static PhpJsonResult Respond(CartAnswer answer, string message, HttpContext http, RequestLocale locale, IPublicDisk disk)
    {
        var code = locale.Value;
        var currency = LaravelTranslator.Default.Get("api.messages.EGP", code);
        if (answer.Id is not { } id)
        {
            return new PhpJsonResult(Php.Obj(("data", null), ("status", "success"), ("message", LaravelTranslator.Default.Get("api.carts.cart_is_empty", code)),
                ("coupon_price", 0L), ("currency", currency), ("vat_percentage", 0L), ("vat_price", 0L), ("shipping_price", 0L), ("total_product", 0L),
                ("total_price", 0L), ("count_of_cart", 0L)));
        }

        var root = ProviderProductEndpoints.Root(http);
        var catalog = answer.Catalog!;
        return new PhpJsonResult(Php.Obj(
            ("data", Php.Obj(
                ("id", id),
                ("store", answer.Store is { } store ? SimpleStore(store, root, disk) : null),
                ("items", Php.List(answer.Lines.Select(line => (object?)Php.Obj(
                    ("id", line.Id),
                    ("quantity", (double)line.Quantity),
                    ("product_detail", Detail(line.Variant, line.Listing, catalog, code, root, disk)),
                    ("total_price", line.Total))))))),
            ("status", "success"),
            ("message", message),
            ("coupon_price", answer.CouponPrice),
            ("currency", currency),
            ("vat_percentage", answer.VatPercentage),
            ("vat_price", answer.VatPrice),
            ("shipping_price", answer.ShippingPrice),
            ("total_product", answer.TotalProduct),
            ("total_price", answer.TotalPrice),
            ("count_of_cart", answer.Count)));
    }

    /// <summary>Client <c>User/SimpleStoreResource</c>.</summary>
    private static PhpMap SimpleStore(Provider store, string root, IPublicDisk disk) => Php.Obj(
        ("id", store.Id),
        ("store_name", PhpInput.Text(store.StoreName)),
        ("is_open", (long)Convert.ToInt32(store.IsOpen)),
        ("phone_code", CountryResources.Nullable(store.PhoneCode)),
        ("phone", CountryResources.Nullable(store.Phone)),
        ("image", ClientCatalogEndpoints.StoreImage(store, root, disk)));

    /// <summary>Client <c>Product/SimpleProductDetailResource</c>.</summary>
    internal static PhpMap Detail(ClientVariantView v, ClientListingView listing, ClientCatalog catalog, string code, string root, IPublicDisk disk)
    {
        var color = v.Variant?.ColorId is { } colorId ? catalog.Data.Colors.GetValueOrDefault(colorId) : null;
        var size = v.Variant?.SizeId is { } sizeId ? catalog.Data.Sizes.GetValueOrDefault(sizeId) : null;
        return Php.Obj(
            ("id", v.Id),
            ("quantity", (double)v.Quantity),
            ("name", listing.Product is { } product ? PhpInput.Text(product.Text(code).Name) : null),
            ("price", (double)v.Price),
            ("is_offer", v.IsOffer),
            ("percentage", (double)v.Percentage.GetValueOrDefault()),
            ("price_after", (double)v.PriceAfter.GetValueOrDefault()),
            ("currency", LaravelTranslator.Default.Get("api.messages.EGP", code)),
            ("color", color is null ? null : ProviderProductEndpoints.Color(color, code, root, disk)),
            ("size", size is null ? null : ProviderProductEndpoints.Size(size, code)),
            ("media", ClientCatalogEndpoints.VariantMedia(v, root, disk)),
            ("is_fav", v.IsFav),
            ("rate", (double)v.RateAvg));
    }
}
