using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Products;
using Ewan.Application.Orders;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Carts;

/// <summary>A cart line (CartItemResource): the listing variant, its listing, and quantity × the offer-or-regular price.</summary>
public sealed record CartLine(long Id, int Quantity, ClientVariantView Variant, ClientListingView Listing, double Total);

/// <summary>
/// <c>cartResponse</c>'s figures. <see cref="Id"/> is null for the empty cart (no cart, or a cart without lines).
/// </summary>
public sealed record CartAnswer(
    long? Id, Provider? Store, IReadOnlyList<CartLine> Lines, ClientCatalog? Catalog,
    double CouponPrice, double VatPercentage, double VatPrice, double ShippingPrice, double TotalProduct, double TotalPrice, long Count)
{
    public static readonly CartAnswer Empty = new(null, null, [], null, 0, 0, 0, 0, 0, 0, 0);
}

/// <summary>A write's outcome: the cart, or Laravel's refusal (422 needed quantity, or the caught 500).</summary>
public sealed record CartOutcome(CartAnswer? Answer, CartRefusal Refusal = CartRefusal.None);

public enum CartRefusal
{
    None,

    /// <summary>422 <c>api.carts.needed_quantity_does_not_available</c>.</summary>
    NeededQuantity,

    /// <summary>The controller's <c>catch (\Exception)</c>: 500 <c>something_went_wrong_please_try_again</c>.</summary>
    Failed,
}

/// <summary><c>GET carts</c>: the viewer's cart priced with the optional coupon <c>code</c> and address.</summary>
public sealed record ShowCart(CatalogViewer Viewer, object? Code, object? AddressId) : IRequest<CartAnswer>;

/// <summary>
/// S-042 <c>POST check_coupon</c> (CheckCouponRequest): the coupon's validity checks (before validation), then the cart
/// priced with it — shipping printed plain (the coupon controller's <c>cartResponse</c>).
/// </summary>
public sealed record CheckCoupon(IValidationData Body, long? UserId, string Locale) : IRequest<CouponCheck>;

/// <summary>The priced cart, or the refusal's message key (422).</summary>
public sealed record CouponCheck(CartAnswer? Answer, string? Refusal);

/// <summary><c>POST carts</c> (CartRequest).</summary>
public sealed record AddToCart(IValidationData Body, long? UserId, string Locale) : IRequest<CartOutcome>;

/// <summary><c>PUT carts/update_count</c> (UpdateProductCountRequest).</summary>
public sealed record UpdateCartCount(IValidationData Body, long? UserId, string Locale) : IRequest<CartOutcome>;

/// <summary><c>DELETE carts/{item_id}</c>: the line must be in the viewer's cart (decision 2).</summary>
public sealed record DeleteCartItem(string ItemId, CatalogViewer Viewer, object? AddressId) : IRequest<CartAnswer>;

/// <summary><c>DELETE carts</c>: drops the viewer's cart.</summary>
public sealed record ClearCart(CatalogViewer Viewer) : IRequest<CartAnswer>;

/// <summary><c>POST carts/reorder/{order_id}</c>: replaces the user's cart with the order's lines.</summary>
public sealed record Reorder(string OrderId, long? UserId) : IRequest<CartOutcome>;

/// <summary>origin/release <c>Api/Client/Cart/CartController</c>, its requests and <c>App\Traits\Cart</c> (S-041).</summary>
public sealed class CartHandlers(IAppDb db, ISettings settings, IMediator mediator) :
    IRequestHandler<ShowCart, CartAnswer>,
    IRequestHandler<CheckCoupon, CouponCheck>,
    IRequestHandler<AddToCart, CartOutcome>,
    IRequestHandler<UpdateCartCount, CartOutcome>,
    IRequestHandler<DeleteCartItem, CartAnswer>,
    IRequestHandler<ClearCart, CartAnswer>,
    IRequestHandler<Reorder, CartOutcome>
{
    public ValueTask<CartAnswer> Handle(ShowCart request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new(AnswerAsync(request.Viewer, request.Code, request.AddressId, cancellationToken));
    }

    public async ValueTask<CouponCheck> Handle(CheckCoupon request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var code = body.Value("code");
        var text = PhpInput.Text(code);
        var coupon = code is null or System.Collections.IEnumerable and not string ? null
            : await db.Coupons.AsNoTracking().OrderBy(c => c.Id).FirstOrDefaultAsync(c => c.Code == text, cancellationToken).ConfigureAwait(false);
        if (coupon is not null && await mediator.Send(new Coupons.CouponRefusal(coupon, request.UserId), cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return new CouponCheck(null, refusal);
        }

        await LaravelValidator.ValidateAsync(body,
            [new("code", "required|exists:coupons,code"), new("guest_token", "nullable"), new("address_id", "nullable|exists:addresses,id")],
            request.Locale, cancellationToken, exists: (attribute, value, _, ct) => attribute == "code"
                ? db.Coupons.AnyAsync(c => c.Code == PhpInput.Text(value), ct)
                : db.Addresses.AnyAsync(a => a.Id == Id(value), ct)).ConfigureAwait(false);
        var viewer = new CatalogViewer(request.UserId, Token(body.Value("guest_token")));
        return new CouponCheck(await AnswerAsync(viewer, code, body.Value("address_id"), cancellationToken, plainShipping: true).ConfigureAwait(false), null);
    }

    public async ValueTask<CartOutcome> Handle(AddToCart request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var token = Token(body.Value("guest_token"));
        var viewer = new CatalogViewer(request.UserId, token);
        var variantId = Id(body.Value("provider_product_detail_id"));
        var quantity = body.Value("quantity");

        // CartRequest::rules(): the stock check runs before validation, on the line already in the cart plus the request.
        var line = await Mine(viewer).SelectMany(c => c.Items).FirstOrDefaultAsync(i => i.ProviderListingVariantId == variantId, cancellationToken).ConfigureAwait(false);
        var stock = await db.ProviderListingVariants.OnSale(db).Where(v => v.Id == variantId).Select(v => (int?)v.Quantity).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (Short(stock, quantity, line?.Quantity ?? 0))
        {
            return new CartOutcome(null, CartRefusal.NeededQuantity);
        }

        await LaravelValidator.ValidateAsync(WithUser(body, request.UserId),
            [new("provider_product_detail_id", "required|exists:provider_product_details,id"), new("quantity", "required|numeric|min:1"),
             new("user_id", "nullable"), new("guest_token", "nullable|required_if:user_id,null")],
            request.Locale, cancellationToken, exists: (_, value, _, ct) => db.ProviderListingVariants.OnSale(db).AnyAsync(v => v.Id == Id(value), ct)).ConfigureAwait(false);

        // guestNewCart for a guest with a token, else useNewCart (the user's cart).
        var cart = await Mine(viewer).Include(c => c.Items).OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (cart is null)
        {
            db.Carts.Add(cart = new Cart { UserId = request.UserId, GuestToken = request.UserId is null ? token : null });
        }

        var added = Whole(quantity);
        if (cart.Items.FirstOrDefault(i => i.ProviderListingVariantId == variantId) is { } existing)
        {
            existing.Quantity += added;
        }
        else
        {
            cart.Items.Add(new CartItem { ProviderListingVariantId = variantId, Quantity = added });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new CartOutcome(await AnswerAsync(viewer, null, body.Value("address_id"), cancellationToken).ConfigureAwait(false));
    }

    public async ValueTask<CartOutcome> Handle(UpdateCartCount request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var token = Token(body.Value("guest_token"));
        var userId = request.UserId;
        var lineId = Id(body.Value("cart_product_id"));

        // rules(): the line of the user's cart or of the token's guest cart, else 404.
        var line = await db.CartItems.Where(i => i.Id == lineId && db.Carts.Any(c => c.Id == i.CartId
                && ((c.UserId == userId && c.GuestToken == null) || (c.UserId == null && c.GuestToken == token))))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        // The variant's findOrFail: a cart line keeps its variant (restrict FK; variant deletes drop their lines), but one no longer
        // on sale (Q-06, Q02-N2) is not found.
        var stock = await db.ProviderListingVariants.OnSale(db).Where(v => v.Id == line.ProviderListingVariantId).Select(v => (int?)v.Quantity)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        var count = body.Value("count");
        if (Short(stock, count, 0))
        {
            return new CartOutcome(null, CartRefusal.NeededQuantity);
        }

        await LaravelValidator.ValidateAsync(WithUser(body, userId),
            [new("count", "required|numeric|min:1"), new("cart_product_id", "required|exists:cart_products,id"),
             new("user_id", "nullable"), new("guest_token", "nullable|required_if:user_id,null|exists:carts,guest_token")],
            request.Locale, cancellationToken, exists: (attribute, value, _, ct) => attribute == "guest_token"
                ? db.Carts.AnyAsync(c => c.GuestToken == PhpInput.Text(value), ct)
                : db.CartItems.AnyAsync(i => i.Id == Id(value), ct)).ConfigureAwait(false);

        line.Quantity = Whole(count);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new CartOutcome(await AnswerAsync(new CatalogViewer(userId, token), null, body.Value("address_id"), cancellationToken).ConfigureAwait(false));
    }

    public async ValueTask<CartAnswer> Handle(DeleteCartItem request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var viewer = request.Viewer;
        var lineId = Id(request.ItemId);
        var line = await Mine(viewer).SelectMany(c => c.Items).FirstOrDefaultAsync(i => i.Id == lineId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();

        // The last line takes its cart with it.
        if (await db.CartItems.CountAsync(i => i.CartId == line.CartId, cancellationToken).ConfigureAwait(false) <= 1)
        {
            await db.Carts.Where(c => c.Id == line.CartId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await db.CartItems.Where(i => i.Id == lineId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        return await AnswerAsync(viewer, null, request.AddressId, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<CartAnswer> Handle(ClearCart request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await Mine(request.Viewer).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return CartAnswer.Empty;
    }

    public async ValueTask<CartOutcome> Handle(Reorder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var orderId = Id(request.OrderId);
        var order = await db.Orders.AsNoTracking().Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.UserId == request.UserId && o.Id == orderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            // No user, or not the user's order: firstOrFail inside the controller's try, so the caught 500.
            return new CartOutcome(null, CartRefusal.Failed);
        }

        var lines = order.Items.OrderBy(i => i.Id).ToList();
        var ids = lines.Select(i => i.ProviderListingVariantId).ToList();
        var stock = await db.ProviderListingVariants.OnSale(db).Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Quantity, cancellationToken).ConfigureAwait(false);

        // Laravel's findOrFail: order lines keep their variant (restrict FK), but one no longer on sale (Q-06, Q02-N2) is not
        // found, the caught 500 as for the order.
        if (lines.Any(item => !stock.ContainsKey(item.ProviderListingVariantId)))
        {
            return new CartOutcome(null, CartRefusal.Failed);
        }

        // A short line refuses (422) and, as Laravel's uncommitted transaction, leaves the cart as it was.
        if (lines.Any(item => stock[item.ProviderListingVariantId] < item.Quantity))
        {
            return new CartOutcome(null, CartRefusal.NeededQuantity);
        }

        var userId = order.UserId;
        await db.Carts.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var cart = new Cart { UserId = userId };
        foreach (var group in lines.GroupBy(i => i.ProviderListingVariantId))
        {
            cart.Items.Add(new CartItem { ProviderListingVariantId = group.Key, Quantity = group.Sum(i => i.Quantity) });
        }

        db.Carts.Add(cart);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new CartOutcome(await AnswerAsync(new CatalogViewer(userId, null), null, order.AddressId, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The viewer's cart: the user's (no guest token), else the token's guest cart.</summary>
    private IQueryable<Cart> Mine(CatalogViewer viewer)
    {
        var token = viewer.GuestToken;
        return viewer.UserId is { } userId
            ? db.Carts.Where(c => c.UserId == userId && c.GuestToken == null)
            : db.Carts.Where(c => c.UserId == null && c.GuestToken == token);
    }

    /// <summary><c>cartResponse</c> + <c>calculationItemsPrice</c>.</summary>
    private async Task<CartAnswer> AnswerAsync(CatalogViewer viewer, object? code, object? addressId, CancellationToken cancellationToken, bool plainShipping = false)
    {
        var cart = await Mine(viewer).AsNoTracking().Include(c => c.Items).OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (cart is null)
        {
            return CartAnswer.Empty;
        }

        if (cart.Items.Count == 0)
        {
            await db.Carts.Where(c => c.Id == cart.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            return CartAnswer.Empty;
        }

        var variantIds = cart.Items.Select(i => i.ProviderListingVariantId).ToList();
        var listingOf = await db.ProviderListingVariants.OnSale(db).Where(v => variantIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, v => v.ProviderListingId, cancellationToken).ConfigureAwait(false);

        // Q-06 (Q02-N2): lines of a store not in good standing are not shown (nor bought at checkout); they stay in the cart.
        var items = cart.Items.Where(i => listingOf.ContainsKey(i.ProviderListingVariantId)).OrderBy(i => i.Id).ToList();
        if (items.Count == 0)
        {
            return CartAnswer.Empty;
        }

        var (listings, catalog) = await ClientCatalogLoader.ListingsAsync(db, listingOf.Values.Distinct().ToList(), viewer, false, cancellationToken).ConfigureAwait(false);
        var lines = items.Select(i =>
        {
            var listing = listings.Single(l => l.Id == listingOf[i.ProviderListingVariantId]);
            var variant = listing.Variants.Single(v => v.Id == i.ProviderListingVariantId);
            return new CartLine(i.Id, i.Quantity, variant, listing, i.Quantity * UnitPrice(variant));
        }).ToList();

        // The cart's store is the first line's provider; shipping is charged per provider of the lines (decision 3).
        var store = catalog.Seller(lines[0].Listing.ProviderUserId).Store;
        var providers = lines.Select(l => l.Listing.ProviderUserId).Distinct().Count();
        var subTotal = lines.Sum(l => l.Total);

        var coupon = PhpInput.Truthy(code) ? await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == PhpInput.Text(code), cancellationToken).ConfigureAwait(false) : null;
        var couponPrice = coupon is null ? 0 : CouponPrice(coupon, subTotal);

        var address = await AddressAsync(viewer.UserId, addressId, cancellationToken).ConfigureAwait(false);
        var shipping = address is null ? 0 : await ShippingAsync(address, store, cancellationToken).ConfigureAwait(false);
        if (await FreeShippingAsync(settings, coupon, (decimal)subTotal, cancellationToken).ConfigureAwait(false))
        {
            shipping = 0;
        }

        var vatSetting = await settings.GetAsync("vat_percentage", "", cancellationToken).ConfigureAwait(false);
        var vatPercentage = vatSetting is string vatText ? Num(vatText) : 1;
        var vat = vatPercentage * subTotal / 100;
        var total = coupon is null ? shipping + subTotal + vat : couponPrice > subTotal ? shipping + vat : subTotal - couponPrice + shipping + vat;
        return new CartAnswer(cart.Id, store, lines, catalog, Round(couponPrice), Round(vatPercentage), Round(vat),
            plainShipping ? Round(shipping) : Round(shipping) * providers * 75 / 100, Round(subTotal), Round(total), items.Sum(i => (long)i.Quantity));
    }

    /// <summary>The user's address: the asked one, else (none asked) the default; guests have none.</summary>
    private Task<Address?> AddressAsync(long? userId, object? addressId, CancellationToken cancellationToken)
    {
        if (userId is null)
        {
            return Task.FromResult<Address?>(null);
        }

        var mine = db.Addresses.AsNoTracking().Where(a => a.UserId == userId);
        if (addressId is not null)
        {
            var id = Id(addressId);
            return mine.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        }

        return mine.Where(a => a.IsDefault).OrderBy(a => a.Id).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary><c>shippingCalculation</c>: by distance to the store (km × <c>shipping_price</c>), or the city's price.</summary>
    private async Task<double> ShippingAsync(Address address, Provider? store, CancellationToken cancellationToken)
    {
        var on = await settings.GetAsync("shipping_on", "", cancellationToken).ConfigureAwait(false);
        switch (PhpInput.Truthy(on) ? PhpInput.Text(on) : "distance")
        {
            case "distance":
                var price = await settings.GetAsync("shipping_price", "", cancellationToken).ConfigureAwait(false);
                var perKm = PhpInput.Truthy(price) ? Num(price) : 1;
                return Distance((double)address.Lat.GetValueOrDefault(), (double)address.Lng.GetValueOrDefault(),
                    (double)(store?.Lat).GetValueOrDefault(), (double)(store?.Lng).GetValueOrDefault()) * perKm;
            case "city":
                var city = await db.Cities.AsNoTracking().FirstOrDefaultAsync(c => c.Id == address.CityId, cancellationToken).ConfigureAwait(false);
                return city is { IsShipping: true } ? (double)city.ShippingPrice : 0;
            default:
                return 0;
        }
    }

    /// <summary>
    /// Free shipping for a cart or a checkout of <paramref name="itemsSubtotal"/> (<see cref="OrderMath.FreeShipping"/> with the
    /// <c>total_product_for_discount_shipping</c> setting): one declaration, so the checkout charges what the cart showed (Q-04, QC F125).
    /// </summary>
    internal static async Task<bool> FreeShippingAsync(ISettings settings, Coupon? coupon, decimal itemsSubtotal, CancellationToken cancellationToken)
    {
        var threshold = await settings.GetAsync("total_product_for_discount_shipping", "", cancellationToken).ConfigureAwait(false);
        return OrderMath.FreeShipping(coupon?.AdditionOptions == "free_shipping", PhpInput.Truthy(threshold) ? (decimal)Num(threshold) : 0, itemsSubtotal);
    }

    /// <summary><c>point2point_distance</c> in km (the cosine is clamped: Laravel's <c>acos</c> of 1 + ε gave NaN, a 500).</summary>
    internal static double Distance(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var cosine = (Math.Sin(Rad(lat1)) * Math.Sin(Rad(lat2))) + (Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Cos(Rad(lng1 - lng2)));
        return Math.Acos(Math.Clamp(cosine, -1, 1)) * 180 / Math.PI * 60 * 1.1515 * 1.609344;
    }

    /// <summary><c>CouponPrice</c>: a value, or a capped percentage of the lines when the coupon applies to all of them.</summary>
    internal static double CouponPrice(Coupon coupon, double subTotal)
    {
        var amount = (double)coupon.DiscountAmount;
        if (coupon.DiscountType == "value")
        {
            return amount;
        }

        var price = (coupon.ApplyCouponOn == "all" ? subTotal : 0) * amount / 100;
        return coupon is { DiscountType: "percentage", MaxDiscount: { } max } && price > (double)max ? (double)max : price;
    }

    /// <summary>The line price: the offer price (<c>price_after_data</c>, 0 when unset) on offer, else the price.</summary>
    internal static double UnitPrice(ClientVariantView variant) =>
        variant.IsOffer ? (double)variant.PriceAfter.GetValueOrDefault() : (double)variant.Price;

    /// <summary>
    /// The pre-validation stock check: stock &lt; already + asked. A missing variant or a non-numeric amount is left to
    /// validation (decision 5).
    /// </summary>
    private static bool Short(int? stock, object? asked, int already) =>
        stock is { } available && (asked is null || (asked is not bool && PhpInput.IsNumeric(PhpInput.Text(asked))))
        && available < already + PhpInput.Number(asked);

    private static OverlayValidationData WithUser(IValidationData body, long? userId) =>
        new OverlayValidationData(body, new Dictionary<string, object?> { ["user_id"] = userId });

    /// <summary>A guest token as Laravel reads it: a scalar's string, else none.</summary>
    private static string? Token(object? value) => value is null or System.Collections.IEnumerable and not string ? null : PhpInput.Text(value);

    /// <summary>An id as MySQL compares a request value: its leading integer (<c>intval</c>); arrays match nothing.</summary>
    private static long Id(object? value) => value is System.Collections.IEnumerable and not string ? -1 : PhpInput.IntVal(value);

    /// <summary>A numeric amount stored in an int column: MySQL rounds half away from zero.</summary>
    private static int Whole(object? value) => (int)Math.Round(PhpInput.Number(value), MidpointRounding.AwayFromZero);

    private static double Num(object? value) => PhpInput.IsNumeric(PhpInput.Text(value)) ? PhpInput.Number(value) : 0;

    private static double Round(double value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
