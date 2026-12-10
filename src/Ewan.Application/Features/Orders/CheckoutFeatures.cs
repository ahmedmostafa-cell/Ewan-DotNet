using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Carts;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Coupons;
using Ewan.Application.Features.Products;
using Ewan.Application.Orders;
using Ewan.Application.Payments;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary><c>POST client/orders</c> (OrderRequest) by the token user.</summary>
public sealed record PlaceOrder(IValidationData Body, long UserId, string Locale) : IRequest<CheckoutOutcome>;

/// <summary>
/// The placed checkout, or Laravel's refusal: a message key answered 422 <c>{status fail, message, data null}</c>
/// (<see cref="DataFirst"/>: the provider-wallet refusal prints <c>data</c> before <c>message</c>).
/// </summary>
public sealed record CheckoutOutcome(PlacedCheckout? Placed, string? Refusal = null, bool DataFirst = false);

/// <summary>The projection to print (decision 1), the orders to notify about (decision 3), the client, and the staff to notify.</summary>
public sealed record PlacedCheckout(ClientOrderView View, IReadOnlyList<Order> Orders, User Client, IReadOnlyList<long> StaffIds);

/// <summary><c>POST client/orders/{id}/is_payment</c> (IsPaymentRequest) by the token user.</summary>
public sealed record ConfirmCardPayment(string OrderId, IValidationData Body, long UserId, string Locale) : IRequest<PaymentOutcome>;

/// <summary>The order and Laravel's message key; <see cref="Refused"/> answers 422 <c>fail</c> with the message and no order.</summary>
public sealed record PaymentOutcome(ClientOrderView? View, string Message, bool Refused = false);

/// <summary>origin/release <c>Api/Client/Order/OrderController@store|isPayment</c> and <c>App\Traits\OrderOperation</c> (S-043).</summary>
public sealed class CheckoutHandlers(IAppDb db, ISettings settings, IMediator mediator, TimeProvider clock, TapVerifier tap, IEnumerable<IInstallmentGateway> installments) :
    IRequestHandler<PlaceOrder, CheckoutOutcome>,
    IRequestHandler<ConfirmCardPayment, PaymentOutcome>
{
    private const string SomethingWentWrong = "api.messages.something_went_wrong_please_try_again";
    private static readonly string[] Cancelled = ["client_cancel", "provider_cancel", "provider_reject"];

    public async ValueTask<CheckoutOutcome> Handle(PlaceOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var userId = request.UserId;

        // OrderRequest::rules() refuses before validating: no cart (or no lines, decision 9), short stock, a refused coupon,
        // a wallet below the items total.
        var cart = await db.Carts.AsNoTracking().Include(c => c.Items).Where(c => c.UserId == userId && c.GuestToken == null).OrderBy(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (cart is null || cart.Items.Count == 0)
        {
            return new CheckoutOutcome(null, "api.carts.cart_is_empty");
        }

        var lines = await LinesAsync(cart, userId, cancellationToken).ConfigureAwait(false);
        if (lines.Count == 0)
        {
            // Q-06 (Q02-N2): every line is of a store no longer on sale, so the cart shows nothing to buy.
            return new CheckoutOutcome(null, "api.carts.cart_is_empty");
        }

        if (lines.Any(l => l.Item.Quantity > l.Variant.Quantity))
        {
            return new CheckoutOutcome(null, "api.carts.check_the_quantity_of_the_products");
        }

        var code = body.Value("code");
        var coupon = code is null or System.Collections.IEnumerable and not string ? null
            : await db.Coupons.AsNoTracking().OrderBy(c => c.Id).FirstOrDefaultAsync(c => c.Code == PhpInput.Text(code), cancellationToken).ConfigureAwait(false);
        if (coupon is not null && await mediator.Send(new CouponRefusal(coupon, userId), cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return new CheckoutOutcome(null, refusal);
        }

        var subTotal = lines.Sum(l => l.Total);
        var couponPrice = coupon is null ? 0 : (decimal)CartHandlers.CouponPrice(coupon, (double)subTotal);
        var vatPercentage = Percentage(await SettingAsync("vat_percentage", cancellationToken).ConfigureAwait(false), 1);
        var wallet = await db.Wallets.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken).ConfigureAwait(false);
        var payType = PhpInput.Text(body.Value("pay_type"));
        if (payType == "wallet" && (wallet is null || wallet.Balance < OrderMath.Totals(subTotal, couponPrice, 0, vatPercentage).Total))
        {
            return new CheckoutOutcome(null, "api.orders.there_is_not_enough_balance");
        }

        await LaravelValidator.ValidateAsync(body,
            [new("address_id", "required|exists:addresses,id,user_id," + userId.ToString(CultureInfo.InvariantCulture)), new("pay_type", "required|in:wallet,card,cash" + string.Concat(installments.Where(g => g.Enabled).Select(g => "," + g.Name))),
             new("code", "nullable|exists:coupons,code"), new("address_data", "nullable"), new("note", "nullable|min:2|max:10000")],
            request.Locale, cancellationToken, exists: (attribute, value, _, ct) => attribute == "code"
                ? db.Coupons.AnyAsync(c => c.Code == PhpInput.Text(value), ct)
                : db.Addresses.AnyAsync(a => a.Id == PhpInput.IntVal(value) && a.UserId == userId, ct)).ConfigureAwait(false);
        var address = await db.Addresses.AsNoTracking().FirstAsync(a => a.Id == PhpInput.IntVal(body.Value("address_id")) && a.UserId == userId, cancellationToken)
            .ConfigureAwait(false);

        // The stores (decision 5): every store of the cart must be open and keep more than min_provider_wallet.
        var groups = lines.GroupBy(l => l.Listing.ProviderUserId).ToList();
        var providerIds = groups.Select(g => g.Key).ToList();
        var stores = await db.Providers.AsNoTracking().Where(p => providerIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => (p.IsOpen, p.Lat, p.Lng), cancellationToken).ConfigureAwait(false);
        if (stores.Values.Any(p => !p.IsOpen))
        {
            return new CheckoutOutcome(null, "api.messages.the_store_is_not_available_now");
        }

        var minimum = (long)PhpInput.Number(await SettingAsync("min_provider_wallet", cancellationToken).ConfigureAwait(false));
        var balances = await db.Wallets.AsNoTracking().Where(w => providerIds.Contains(w.UserId)).ToDictionaryAsync(w => w.UserId, w => w.Balance, cancellationToken)
            .ConfigureAwait(false);
        if (providerIds.Any(id => (long)decimal.Truncate(balances.GetValueOrDefault(id)) <= minimum))
        {
            return new CheckoutOutcome(null, "dashboard.provider.order.messages.this_provider_not_available_now", DataFirst: true);
        }

        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var checkout = new Checkout { UserId = userId, Code = Guid.NewGuid().ToString("N") };
        db.Checkouts.Add(checkout);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Laravel's random 6-digit match_order_code, made unique from the checkout id.
        checkout.Code = (100000 + checkout.Id).ToString(CultureInfo.InvariantCulture);

        // Stock leaves the variants atomically (decision 7): a concurrent checkout that took it first refuses this one.
        foreach (var line in lines)
        {
            var (variantId, quantity) = (line.Variant.Id, line.Item.Quantity);
            if (await db.ProviderListingVariants.Where(v => v.Id == variantId && v.Quantity >= quantity)
                    .ExecuteUpdateAsync(s => s.SetProperty(v => v.Quantity, v => v.Quantity - quantity), cancellationToken).ConfigureAwait(false) == 0)
            {
                return new CheckoutOutcome(null, "api.carts.check_the_quantity_of_the_products");
            }

            var productVariantId = line.ProductVariantId;
            await db.ProductVariants.Where(v => v.Id == productVariantId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Quantity, v => v.Quantity >= quantity ? v.Quantity - quantity : 0), cancellationToken).ConfigureAwait(false);
        }

        // The coupon is used once per checkout (decision 4), within its limit even under concurrency.
        if (coupon is not null)
        {
            var couponId = coupon.Id;
            if (await db.Coupons.Where(c => c.Id == couponId && c.MaxUsedNum != null && c.NumOfUsed < c.MaxUsedNum)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.NumOfUsed, c => c.NumOfUsed + 1), cancellationToken).ConfigureAwait(false) == 0)
            {
                return new CheckoutOutcome(null, "api.coupons.coupon_is_expired");
            }

            db.CouponRedemptions.Add(new CouponRedemption { CouponId = couponId, CheckoutId = checkout.Id, UserId = userId, Discount = OrderMath.Round(couponPrice) });
        }

        var orders = await OrdersAsync(checkout, groups, stores, address, coupon, couponPrice, subTotal, vatPercentage, body, payType, cancellationToken).ConfigureAwait(false);
        var representative = orders[^1];
        checkout.RepresentativeOrderId = representative.Id;

        if (payType == "wallet" && !await PayFromWalletAsync(checkout, orders, wallet!.Id, userId, cancellationToken).ConfigureAwait(false))
        {
            return new CheckoutOutcome(null, "api.orders.there_is_not_enough_balance");
        }

        await db.Carts.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        var client = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        var staff = await db.Users.AsNoTracking().Where(u => u.AccountType == AccountTypes.Staff).OrderBy(u => u.Id).Select(u => u.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var view = await ClientOrderLoader.LoadAsync(db, orders, userId, cancellationToken).ConfigureAwait(false);
        return new CheckoutOutcome(new PlacedCheckout(view, orders, client, staff));
    }

    public async ValueTask<PaymentOutcome> Handle(ConfirmCardPayment request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        await LaravelValidator.ValidateAsync(body, [new("transactionId", "required|string|max:255")], request.Locale, cancellationToken).ConfigureAwait(false);
        var userId = request.UserId;
        var id = long.TryParse(request.OrderId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : -1;
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.UserId == userId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        if (order.PayType != "card")
        {
            return new PaymentOutcome(await ClientOrderLoader.LoadAsync(db, [order], userId, cancellationToken).ConfigureAwait(false), "api.orders.confirm_the_payment_method");
        }

        // A transaction id already recorded posts nothing again (R-01 §9).
        var reference = PhpInput.Text(body.Value("transactionId"));
        var recorded = await db.Payments.AnyAsync(p => p.GatewayProvider == "tap" && p.GatewayReference == reference, cancellationToken).ConfigureAwait(false);
        var payable = order.IsPayment != "paid" && !Cancelled.Contains(order.Status);

        // Q-04 (E1): a new id is looked up with Tap when verification is configured; without a key it is trusted and flagged.
        var lookup = recorded ? null : await tap.LookUpAsync(reference, cancellationToken).ConfigureAwait(false);
        if (!payable && lookup is { MoneyTaken: true })
        {
            // A new capture for a paid or cancelled order is kept, unallocated, for the accountant — never moved to a sibling.
            db.Payments.Add(Capture(order, reference, "unallocated", lookup.Charge?.Amount ?? 0, lookup));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (order.IsPayment == "paid")
        {
            return new PaymentOutcome(await ClientOrderLoader.LoadAsync(db, [order], userId, cancellationToken).ConfigureAwait(false), "api.orders.the_order_has_been_prepaid");
        }

        if (!payable || lookup is null)
        {
            return new PaymentOutcome(null, SomethingWentWrong, Refused: true);
        }

        // Scope (decision 8): the representative order pays the checkout's unpaid card orders (the app charged the checkout
        // total), any other order only itself. Q-04: a verified charge must pay exactly that amount; a representative order
        // paid later from its own screen (the app charges that order's total) pays itself only.
        var checkout = await db.Checkouts.AsNoTracking().FirstAsync(c => c.Id == order.CheckoutId, cancellationToken).ConfigureAwait(false);
        var whole = checkout.RepresentativeOrderId == order.Id;
        var targets = whole
            ? await db.Orders.Where(o => o.CheckoutId == order.CheckoutId && o.PayType == "card" && o.IsPayment != "paid" && !Cancelled.Contains(o.Status))
                .OrderBy(o => o.Id).ToListAsync(cancellationToken).ConfigureAwait(false)
            : [order];
        if (!lookup.Pays(targets.Sum(o => o.Total)))
        {
            if (!lookup.Pays(order.Total))
            {
                // Unverified, or captured for another amount or currency: refused; money Tap did take waits for the accountant.
                if (lookup.Captured)
                {
                    db.Payments.Add(Capture(order, reference, "unallocated", lookup.Charge!.Amount, lookup));
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }

                return new PaymentOutcome(null, SomethingWentWrong, Refused: true);
            }

            (whole, targets) = (false, [order]);
        }

        var payment = Capture(order, reference, whole ? "checkout" : "order", targets.Sum(o => o.Total), lookup);
        foreach (var target in targets)
        {
            target.IsPayment = "paid";
            payment.Allocations.Add(new PaymentAllocation { OrderId = target.Id, Amount = target.Total });
        }

        db.Payments.Add(payment);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new PaymentOutcome(await ClientOrderLoader.LoadAsync(db, [order], userId, cancellationToken).ConfigureAwait(false), "api.orders.paid_successfully");
    }

    /// <summary>
    /// A card payment through Tap: verified (Tap's answer kept), or — verification off — trusted as Laravel trusted it and
    /// flagged for the accountant (E1). An unallocated capture is always flagged: its money must be refunded or placed by hand.
    /// </summary>
    private Payment Capture(Order order, string reference, string scope, decimal amount, TapLookup lookup) => new()
    {
        Purpose = scope == "checkout" ? "checkout" : "order",
        CheckoutId = order.CheckoutId,
        OrderId = scope == "checkout" ? null : order.Id,
        UserId = order.UserId,
        Method = "card",
        Currency = lookup.Charge?.Currency ?? lookup.Currency,
        Amount = amount,
        Status = "captured",
        Scope = scope,
        GatewayProvider = "tap",
        GatewayReference = reference,
        IdempotencyKey = "tap:" + reference,
        NeedsReview = lookup.NeedsReview || scope == "unallocated",
        GatewayResponse = lookup.Charge?.Raw,
        CapturedAt = clock.GetUtcNow().UtcDateTime,
    };

    /// <summary>The cart's lines with their listing variants, in cart order: those the cart shows (Q-06, Q02-N2: on sale).</summary>
    private async Task<List<CheckoutLine>> LinesAsync(Cart cart, long userId, CancellationToken cancellationToken)
    {
        var variantIds = cart.Items.Select(i => i.ProviderListingVariantId).ToList();
        var rows = await db.ProviderListingVariants.AsNoTracking().OnSale(db).Where(v => variantIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, v => (v.ProviderListingId, v.ProductVariantId), cancellationToken).ConfigureAwait(false);
        var items = cart.Items.Where(i => rows.ContainsKey(i.ProviderListingVariantId)).OrderBy(i => i.Id).ToList();
        var (listings, _) = await ClientCatalogLoader.ListingsAsync(db, rows.Values.Select(r => r.ProviderListingId).Distinct().ToList(), new CatalogViewer(userId, null), false,
            cancellationToken).ConfigureAwait(false);
        return items.Select(i =>
        {
            var (listingId, productVariantId) = rows[i.ProviderListingVariantId];
            var listing = listings.Single(l => l.Id == listingId);
            var variant = listing.Variants.Single(v => v.Id == i.ProviderListingVariantId);

            // The offer price (price_after_data, 0 when unset) on offer, else the price.
            var unit = variant.IsOffer ? variant.PriceAfter.GetValueOrDefault() : variant.Price;
            return new CheckoutLine(i, variant, listing, productVariantId, unit, i.Quantity * unit);
        }).ToList();
    }

    /// <summary><c>addProduct</c>: one order per store with its lines, shipping (decision 6), coupon share (decision 4), VAT and app price.</summary>
    private async Task<List<Order>> OrdersAsync(Checkout checkout, List<IGrouping<long, CheckoutLine>> groups, Dictionary<long, (bool IsOpen, decimal? Lat, decimal? Lng)> stores,
        Address address,
        Coupon? coupon, decimal couponPrice, decimal subTotal, decimal vatPercentage, IValidationData body, string payType, CancellationToken cancellationToken)
    {
        var shippingOn = await SettingAsync("shipping_on", cancellationToken).ConfigureAwait(false);
        var byCity = (PhpInput.Truthy(shippingOn) ? PhpInput.Text(shippingOn) : "distance") == "city";
        var perKm = await SettingAsync("shipping_price", cancellationToken).ConfigureAwait(false);
        var city = await db.Cities.AsNoTracking().FirstOrDefaultAsync(c => c.Id == address.CityId, cancellationToken).ConfigureAwait(false);
        var app = await SettingAsync("app_percentage", cancellationToken).ConfigureAwait(false);
        var appPercentage = app is string stored ? Num(stored) : 0;
        var appRate = Percentage(app, 1);
        var note = body.Value("note");
        var snapshot = JsonSerializer.Serialize(new
        {
            address.Id,
            address.Name,
            address.FullName,
            address.PhoneCode,
            address.Phone,
            address.Lat,
            address.Lng,
            address.CountryId,
            address.CityId,
            address.LocationDescription,
            address.PostalCode,
            address.Note,
        });

        // Q-04 (QC F125): the cart's free-shipping rule (coupon or subtotal threshold) on the whole checkout, as the cart showed it.
        var freeShipping = await CartHandlers.FreeShippingAsync(settings, coupon, subTotal, cancellationToken).ConfigureAwait(false);
        var orders = new List<Order>();
        var allocated = 0m;
        foreach (var group in groups)
        {
            var items = group.Sum(l => l.Total);
            // A store without a stores row (or coordinates) is measured from 0,0, as in the cart (S-041). Laravel rounds only
            // when storing (double(8,2) columns): shipping and VAT enter the total unrounded.
            var store = stores.GetValueOrDefault(group.Key);
            var distance = byCity ? 0 : (decimal)CartHandlers.Distance((double)address.Lat.GetValueOrDefault(), (double)address.Lng.GetValueOrDefault(),
                (double)store.Lat.GetValueOrDefault(), (double)store.Lng.GetValueOrDefault());
            var shipping = freeShipping ? 0
                : byCity ? (city is { IsShipping: true } ? city.ShippingPrice * 75 / 100 : 0)
                : distance * (PhpInput.Truthy(perKm) ? Num(PhpInput.Text(perKm)) : 1);

            // The last order takes what the others' proportional shares leave of the coupon.
            var last = orders.Count == groups.Count - 1;
            var discount = last ? couponPrice - allocated : OrderMath.Round(couponPrice * items / Math.Max(subTotal, 0.01m));
            allocated += discount;
            var vat = vatPercentage * items / 100;
            var total = Math.Max(items - discount, 0) + shipping + vat;
            var order = new Order
            {
                CheckoutId = checkout.Id,
                UserId = checkout.UserId,
                ProviderUserId = group.Key,
                AddressId = address.Id,
                AddressData = snapshot,
                PayType = payType,
                ItemsTotal = items,
                Discount = OrderMath.Round(discount),
                ShippingPrice = OrderMath.Round(shipping),
                VatPercentage = vatPercentage,
                VatPrice = OrderMath.Round(vat),
                AppPercentage = appPercentage,
                Total = OrderMath.Round(total),
                AppPrice = OrderMath.Round(appRate * total / 100),
                Distance = OrderMath.Round(distance),
                Notes = note is null ? null : PhpInput.Text(note),
                ReceiptCode = ReceiptCode(),
            };
            foreach (var line in group)
            {
                order.Items.Add(new OrderItem
                {
                    ProviderListingVariantId = line.Variant.Id,
                    MainPrice = line.Variant.Price,
                    HaveOffer = line.Variant.IsOffer,
                    Price = line.Unit,
                    Quantity = line.Item.Quantity,
                    TotalPrice = line.Total,
                });
            }

            order.StatusHistory.Add(new OrderStatusHistory { Status = "pending", ChangedByUserId = checkout.UserId });
            db.Orders.Add(order);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            orders.Add(order);
        }

        return orders;
    }

    /// <summary>
    /// Decision 2: the wallet pays the checkout total — atomically, so a balance spent meanwhile (or short of the shipping the
    /// pre-check ignored) refuses the checkout.
    /// </summary>
    private async Task<bool> PayFromWalletAsync(Checkout checkout, List<Order> orders, long walletId, long userId, CancellationToken cancellationToken)
    {
        var total = orders.Sum(o => o.Total);
        if (await db.Wallets.Where(w => w.Id == walletId && w.Balance >= total)
                .ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, w => w.Balance - total), cancellationToken).ConfigureAwait(false) == 0)
        {
            return false;
        }

        var after = await db.Wallets.AsNoTracking().Where(w => w.Id == walletId).Select(w => w.Balance).FirstAsync(cancellationToken).ConfigureAwait(false);
        var payment = new Payment
        {
            Purpose = "checkout",
            CheckoutId = checkout.Id,
            UserId = userId,
            Method = "wallet",
            Amount = total,
            Status = "captured",
            Scope = "checkout",
            IdempotencyKey = "checkout:" + checkout.Id.ToString(CultureInfo.InvariantCulture),
            CapturedAt = clock.GetUtcNow().UtcDateTime,
        };
        foreach (var order in orders)
        {
            order.IsPayment = "paid";
            payment.Allocations.Add(new PaymentAllocation { OrderId = order.Id, Amount = order.Total });
        }

        db.Payments.Add(payment);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = userId,
            WalletId = walletId,
            Type = "withdrawal",
            BalanceBefore = after + total,
            BalanceAfter = after,
            Amount = total,
            OrderId = orders[^1].Id,
            PaymentId = payment.Id,
        });
        return true;
    }

    private Task<object?> SettingAsync(string key, CancellationToken cancellationToken) => settings.GetAsync(key, "", cancellationToken);

    /// <summary><c>setting(x) != null ? setting(x) : fallback</c>: an absent or empty setting falls back (PHP loose null).</summary>
    private static decimal Percentage(object? value, decimal fallback) => value is string { Length: > 0 } text ? Num(text) : fallback;

    private static decimal Num(string text) => PhpInput.IsNumeric(text) ? (decimal)PhpInput.Number(text) : 0;

    /// <summary>The delivery confirmation code (R-01 §7.9): 8 characters without look-alikes.</summary>
    private static string ReceiptCode()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return string.Create(8, alphabet, (chars, letters) =>
        {
            for (var i = 0; i < chars.Length; i++)
            {
                chars[i] = letters[RandomNumberGenerator.GetInt32(letters.Length)];
            }
        });
    }

    private sealed record CheckoutLine(CartItem Item, ClientVariantView Variant, ClientListingView Listing, long ProductVariantId, decimal Unit, decimal Total);
}
