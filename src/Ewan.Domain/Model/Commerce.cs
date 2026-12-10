namespace Ewan.Domain.Model;

/// <summary>One cart per user or per guest token.</summary>
public class Cart : Entity
{
    public long? UserId { get; set; }

    public string? GuestToken { get; set; }

    public List<CartItem> Items { get; } = [];
}

public class CartItem : Entity
{
    public long CartId { get; set; }

    public long ProviderListingVariantId { get; set; }

    public int Quantity { get; set; }
}

public class Favourite : Entity
{
    public long? UserId { get; set; }

    public string? GuestToken { get; set; }

    public long ProviderListingVariantId { get; set; }
}

/// <summary>Coupons: audience (who) and merchandise scope (what) are separate (R-01 §7.10).</summary>
public class Coupon : Entity
{
    public string Code { get; set; } = "";

    /// <summary>value, percentage.</summary>
    public string DiscountType { get; set; } = "value";

    public decimal DiscountAmount { get; set; }

    public decimal? MaxDiscount { get; set; }

    /// <summary>Null = not set (Laravel: such a coupon counts as used up; S-042).</summary>
    public int? MaxUsedNum { get; set; }

    public int NumOfUsed { get; set; }

    /// <summary>Null = no per-user limit.</summary>
    public int? MaxUsedForUser { get; set; }

    public DateTime? StartAt { get; set; }

    public DateTime? EndAt { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>all, special_products, special_categories.</summary>
    public string ApplyCouponOn { get; set; } = "all";

    /// <summary>free_shipping or null (API keeps the legacy name <c>addtion_options</c>).</summary>
    public string? AdditionOptions { get; set; }

    /// <summary>everyone, users, segments — exactly one mode.</summary>
    public string Audience { get; set; } = "everyone";

    public long? AddedByUserId { get; set; }

    public string? ImageFile { get; set; }
}

/// <summary>Merchandise scope: a product or category the coupon applies to.</summary>
public class CouponTarget
{
    public long CouponId { get; set; }

    /// <summary>product, category.</summary>
    public string TargetType { get; set; } = "";

    public long TargetId { get; set; }
}

public class CouponUser
{
    public long CouponId { get; set; }

    public long UserId { get; set; }

    public DateTime? NotifiedAt { get; set; }
}

public class CouponSegment
{
    public long CouponId { get; set; }

    /// <summary>new_customers, clients, providers.</summary>
    public string Segment { get; set; } = "";
}

public class CouponRedemption : Entity
{
    public long CouponId { get; set; }

    public long CheckoutId { get; set; }

    public long UserId { get; set; }

    public decimal Discount { get; set; }
}

/// <summary>One client checkout grouping the per-provider orders (replaces match_order_code).</summary>
public class Checkout : Entity
{
    public long UserId { get; set; }

    public string Code { get; set; } = "";

    /// <summary>The order returned to the app at creation (R-01 §8.1–8.2).</summary>
    public long? RepresentativeOrderId { get; set; }

    public List<Order> Orders { get; } = [];
}

/// <summary>A per-provider order with all totals and the delivery fields (R-01 §3.4–3.5, §7.9).</summary>
public class Order : Entity
{
    public long CheckoutId { get; set; }

    public long UserId { get; set; }

    public long ProviderUserId { get; set; }

    public long? AddressId { get; set; }

    /// <summary>Address snapshot (JSON).</summary>
    public string? AddressData { get; set; }

    /// <summary>pending, preparing, exit_from_the_store, in_the_way, delivered, finished, client_cancel, provider_reject, provider_cancel.</summary>
    public string Status { get; set; } = "pending";

    /// <summary>wallet, card, cash, tabby, tamara.</summary>
    public string PayType { get; set; } = "cash";

    /// <summary>not_paid, paid.</summary>
    public string IsPayment { get; set; } = "not_paid";

    public decimal ItemsTotal { get; set; }

    public decimal Discount { get; set; }

    public decimal ShippingPrice { get; set; }

    public decimal VatPercentage { get; set; }

    public decimal VatPrice { get; set; }

    public decimal AppPercentage { get; set; }

    /// <summary>Laravel's <c>order_prices.app_price</c>: (the app percentage setting, else 1)% of the total, at checkout (S-043).</summary>
    public decimal AppPrice { get; set; }

    public decimal Total { get; set; }

    public decimal? Distance { get; set; }

    public long? RejectReasonId { get; set; }

    public string? RejectReason { get; set; }

    public string? Notes { get; set; }

    public long? DeliveryAgentId { get; set; }

    public DateTime? AssignedAt { get; set; }

    public string ReceiptCode { get; set; } = "";

    public DateTime? ReceiptConfirmedAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public List<OrderItem> Items { get; } = [];

    public List<OrderStatusHistory> StatusHistory { get; } = [];
}

public class OrderItem : Entity
{
    public long OrderId { get; set; }

    public long ProviderListingVariantId { get; set; }

    /// <summary>Product snapshot (JSON: name, color, size, image).</summary>
    public string? ProductData { get; set; }

    public decimal MainPrice { get; set; }

    public decimal Price { get; set; }

    public bool HaveOffer { get; set; }

    public int Quantity { get; set; }

    public decimal TotalPrice { get; set; }
}

public class OrderStatusHistory : Entity
{
    public long OrderId { get; set; }

    public string Status { get; set; } = "";

    public long? ChangedByUserId { get; set; }
}

public class RejectReason : Entity
{
    /// <summary>client, provider; null when not set (Laravel's nullable type).</summary>
    public string? Type { get; set; }

    /// <summary>Optional category the reason applies to (Laravel: ON DELETE SET NULL; categories are soft-deleted here).</summary>
    public long? CategoryId { get; set; }

    public List<RejectReasonTranslation> Translations { get; } = [];
}

public class RejectReasonTranslation : Translation
{
    public long RejectReasonId { get; set; }

    public string? Name { get; set; }

    public string? Desc { get; set; }
}

public class OrderReturn : Entity
{
    public long OrderId { get; set; }

    public long UserId { get; set; }

    /// <summary>Laravel <c>return_orders.text</c>.</summary>
    public string? Reason { get; set; }

    /// <summary>Laravel <c>return_orders.emoji</c>: the client's 1–5 rating of the experience.</summary>
    public int? Emoji { get; set; }

    /// <summary>pending, accepted, rejected, partially_accepted.</summary>
    public string Status { get; set; } = "pending";

    public List<ReturnItem> Items { get; } = [];

    public List<ReturnImage> Images { get; } = [];
}

public class ReturnItem : Entity
{
    public long ReturnId { get; set; }

    public long OrderItemId { get; set; }

    public int Quantity { get; set; }

    public decimal ReturnedPrice { get; set; }

    /// <summary>What acceptance credited for the line (Laravel <c>order_items.returned_price</c>; E3), null until accepted.</summary>
    public decimal? AcceptedPrice { get; set; }

    /// <summary>pending, accepted, rejected.</summary>
    public string Status { get; set; } = "pending";

    /// <summary>The store's reason for a rejection (Laravel <c>return_order_items.reject_reason</c>, never filled; Q-06 DEC-S047-6).</summary>
    public string? RejectReason { get; set; }
}

public class ReturnImage : Entity
{
    public long ReturnId { get; set; }

    public string File { get; set; } = "";

    public int Sort { get; set; }
}

/// <summary>Delivery men: no login, no app (R-01 §3.5).</summary>
public class DeliveryAgent : Entity
{
    public string Name { get; set; } = "";

    public string? PhoneCode { get; set; }

    public string Phone { get; set; } = "";

    public bool IsActive { get; set; } = true;
}
