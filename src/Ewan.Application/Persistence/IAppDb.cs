using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Ewan.Application.Persistence;

/// <summary>
/// The application database as features see it (S-016 clarification 1): the sets ported routes use plus
/// <see cref="SaveChangesAsync"/>. Implemented by Infrastructure's <c>AppDbContext</c>; grows story by story.
/// </summary>
public interface IAppDb
{
    DbSet<User> Users { get; }

    DbSet<Country> Countries { get; }

    DbSet<City> Cities { get; }

    DbSet<District> Districts { get; }

    DbSet<Provider> Providers { get; }

    DbSet<ContentBlock> ContentBlocks { get; }

    DbSet<Setting> Settings { get; }

    DbSet<Contact> Contacts { get; }

    DbSet<Category> Categories { get; }

    DbSet<CategoryFeature> CategoryFeatures { get; }

    DbSet<CategorySize> CategorySizes { get; }

    DbSet<ProviderCategory> ProviderCategories { get; }

    DbSet<Color> Colors { get; }

    DbSet<Size> Sizes { get; }

    DbSet<Feature> Features { get; }

    DbSet<FeatureValue> FeatureValues { get; }

    DbSet<Product> Products { get; }

    DbSet<ProductCategory> ProductCategories { get; }

    DbSet<ProductVariant> ProductVariants { get; }

    DbSet<ProductImage> ProductImages { get; }

    DbSet<Search> Searches { get; }

    DbSet<CartItem> CartItems { get; }

    DbSet<OrderItem> OrderItems { get; }

    DbSet<Order> Orders { get; }

    DbSet<Checkout> Checkouts { get; }

    DbSet<OrderStatusHistory> OrderStatusHistory { get; }

    DbSet<WalletTransaction> WalletTransactions { get; }

    DbSet<Payment> Payments { get; }

    DbSet<PaymentAllocation> PaymentAllocations { get; }

    DbSet<Refund> Refunds { get; }

    DbSet<PaymentEvent> PaymentEvents { get; }

    DbSet<VendorLedgerEntry> VendorLedgerEntries { get; }

    DbSet<VendorPayout> VendorPayouts { get; }

    DbSet<CashCollection> CashCollections { get; }

    DbSet<DeliveryAgent> DeliveryAgents { get; }

    DbSet<OrderReturn> Returns { get; }

    DbSet<ReturnItem> ReturnItems { get; }

    DbSet<Coupon> Coupons { get; }

    DbSet<CouponTarget> CouponTargets { get; }

    DbSet<CouponUser> CouponUsers { get; }

    DbSet<CouponSegment> CouponSegments { get; }

    DbSet<CouponRedemption> CouponRedemptions { get; }

    DbSet<RejectReason> RejectReasons { get; }

    DbSet<RateTitle> RateTitles { get; }

    DbSet<Rating> Ratings { get; }

    DbSet<RatingImage> RatingImages { get; }

    DbSet<Slider> Sliders { get; }

    DbSet<Wallet> Wallets { get; }

    DbSet<Withdrawal> Withdrawals { get; }

    DbSet<Device> Devices { get; }

    DbSet<Favourite> Favourites { get; }

    DbSet<Cart> Carts { get; }

    DbSet<ProviderListing> ProviderListings { get; }

    DbSet<ProviderListingVariant> ProviderListingVariants { get; }

    DbSet<Address> Addresses { get; }

    DbSet<PhoneChangeRequest> PhoneChangeRequests { get; }

    DbSet<Notification> Notifications { get; }

    DbSet<Role> Roles { get; }

    DbSet<PermissionLabel> PermissionLabels { get; }

    DbSet<PermissionCategory> PermissionCategories { get; }

    DbSet<Permission> Permissions { get; }

    DbSet<RolePermission> RolePermissions { get; }

    /// <summary>A database transaction (country + cascade writes are atomic).</summary>
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Provider-specific write failures features map to Laravel bodies (classification stays in Infrastructure).</summary>
public interface IDbErrors
{
    /// <summary>A foreign key refused the delete (MySQL 1451).</summary>
    bool IsRestrictViolation(Exception exception);

    /// <summary>A unique index refused the write (MySQL 1062).</summary>
    bool IsUniqueViolation(Exception exception);
}
