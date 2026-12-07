using System.Text;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ewan.Infrastructure.Data;

/// <summary>
/// The new Ewan database (R-01, approved and Codex-signed design: docs/design/R-01-schema-design.md §3, §7–§9).
/// MySQL 8, utf8mb4, snake_case names, decimal money, no cascading deletes except a parent's own translations and
/// cart lines, soft delete only on users, products, variants and categories.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), Application.Persistence.IAppDb
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Provider> Providers => Set<Provider>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<PermissionLabel> PermissionLabels => Set<PermissionLabel>();
    public DbSet<PermissionCategory> PermissionCategories => Set<PermissionCategory>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<PhoneChangeRequest> PhoneChangeRequests => Set<PhoneChangeRequest>();
    public DbSet<Search> Searches => Set<Search>();
    public Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        Database.BeginTransactionAsync(cancellationToken);

    public DbSet<Country> Countries => Set<Country>();
    public DbSet<City> Cities => Set<City>();
    public DbSet<District> Districts => Set<District>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<CategoryFeature> CategoryFeatures => Set<CategoryFeature>();
    public DbSet<CategorySize> CategorySizes => Set<CategorySize>();
    public DbSet<ProviderCategory> ProviderCategories => Set<ProviderCategory>();
    public DbSet<Color> Colors => Set<Color>();
    public DbSet<Size> Sizes => Set<Size>();
    public DbSet<Feature> Features => Set<Feature>();
    public DbSet<FeatureValue> FeatureValues => Set<FeatureValue>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<ProviderListing> ProviderListings => Set<ProviderListing>();
    public DbSet<ProviderListingVariant> ProviderListingVariants => Set<ProviderListingVariant>();
    public DbSet<Rating> Ratings => Set<Rating>();
    public DbSet<RatingImage> RatingImages => Set<RatingImage>();
    public DbSet<RateTitle> RateTitles => Set<RateTitle>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Favourite> Favourites => Set<Favourite>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<CouponTarget> CouponTargets => Set<CouponTarget>();
    public DbSet<CouponUser> CouponUsers => Set<CouponUser>();
    public DbSet<CouponSegment> CouponSegments => Set<CouponSegment>();
    public DbSet<CouponRedemption> CouponRedemptions => Set<CouponRedemption>();
    public DbSet<Checkout> Checkouts => Set<Checkout>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<RejectReason> RejectReasons => Set<RejectReason>();
    public DbSet<OrderReturn> Returns => Set<OrderReturn>();
    public DbSet<ReturnItem> ReturnItems => Set<ReturnItem>();
    public DbSet<ReturnImage> ReturnImages => Set<ReturnImage>();
    public DbSet<DeliveryAgent> DeliveryAgents => Set<DeliveryAgent>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<PaymentEvent> PaymentEvents => Set<PaymentEvent>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<VendorLedgerEntry> VendorLedgerEntries => Set<VendorLedgerEntry>();
    public DbSet<VendorPayout> VendorPayouts => Set<VendorPayout>();
    public DbSet<CashCollection> CashCollections => Set<CashCollection>();
    public DbSet<Withdrawal> Withdrawals => Set<Withdrawal>();
    public DbSet<ContentBlock> ContentBlocks => Set<ContentBlock>();
    public DbSet<Slider> Sliders => Set<Slider>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    /// <summary>Columns that hold long text or JSON (everything else is varchar(255)).</summary>
    private static readonly HashSet<string> LongText = new(StringComparer.Ordinal)
    {
        "Desc", "Data", "Payload", "GatewayResponse", "AddressData", "ProductData", "BankData", "Details", "Message",
        "Review", "Features", "ProductIds", "Note", "Value", "Notes", "RejectReason", "RejectedReason", "Reason",
        "LocationDescription", "LocationInstruction", "BanReason",
    };

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
        configurationBuilder.Properties<string>().HaveMaxLength(255);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasCharSet("utf8mb4");

        People(modelBuilder);
        Geography(modelBuilder);
        Catalogue(modelBuilder);
        Commerce(modelBuilder);
        Money(modelBuilder);
        Content(modelBuilder);

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            entity.SetTableName(Plural(Snake(entity.ClrType.Name)));
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(Snake(property.Name));
                if (property.ClrType == typeof(string) && LongText.Contains(property.Name))
                {
                    property.SetMaxLength(null);
                    property.SetColumnType("text");
                }
            }

            foreach (var key in entity.GetForeignKeys())
            {
                // Translations and cart lines go with their parent; nothing else cascades (R-01 §2). An order forgets a
                // deleted address like Laravel's onDelete('set null') — its address_data snapshot stays (S-027 decision 2).
                var parent = key.PrincipalEntityType.ClrType;
                key.DeleteBehavior = typeof(Translation).IsAssignableFrom(entity.ClrType)
                    || (entity.ClrType == typeof(CartItem) && parent == typeof(Cart))
                    || (entity.ClrType == typeof(RolePermission) && parent == typeof(Role))
                    ? DeleteBehavior.Cascade
                    : entity.ClrType == typeof(Order) && parent == typeof(Address) ? DeleteBehavior.SetNull : DeleteBehavior.Restrict;
            }
        }

        modelBuilder.Entity<OrderStatusHistory>().ToTable("order_status_history");
        modelBuilder.Entity<OrderReturn>().ToTable("returns");
    }

    private static void People(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.HasQueryFilter(u => u.DeletedAt == null);
            // R-01 §8.3: uniqueness among live rows only, via a generated marker (NULL once soft-deleted).
            e.Property<int?>("IsLive").HasComputedColumnSql("(CASE WHEN `deleted_at` IS NULL THEN 1 ELSE NULL END)", stored: true);
            e.HasIndex("AccountType", "PhoneCode", "Phone", "IsLive").IsUnique();
            e.HasIndex("Email", "IsLive").IsUnique();
            e.Property(u => u.AccountType).HasMaxLength(20);
            e.Property(u => u.PhoneCode).HasMaxLength(8);
            e.Property(u => u.Phone).HasMaxLength(30);
            e.Property(u => u.Locale).HasMaxLength(8);
            e.HasOne(u => u.Role).WithMany().HasForeignKey(u => u.RoleId);
            e.HasOne<Country>().WithMany().HasForeignKey(u => u.CountryId);
            e.HasOne<City>().WithMany().HasForeignKey(u => u.CityId);
        });
        b.Entity<Provider>(e =>
        {
            e.HasIndex(p => p.UserId).IsUnique();
            e.HasOne(p => p.User).WithOne(u => u.Provider).HasForeignKey<Provider>(p => p.UserId);
            Coordinates(e, p => p.Lat, p => p.Lng);
            e.HasOne<Country>().WithMany().HasForeignKey(p => p.CountryId);
            e.HasOne<City>().WithMany().HasForeignKey(p => p.CityId);
            e.HasOne<District>().WithMany().HasForeignKey(p => p.DistrictId);
        });
        Translated<Role, RoleTranslation>(b, r => r.Translations, t => t.RoleId);
        Translated<PermissionLabel, PermissionLabelTranslation>(b, l => l.Translations, t => t.PermissionLabelId);
        Translated<PermissionCategory, PermissionCategoryTranslation>(b, c => c.Translations, t => t.PermissionCategoryId);
        Translated<Permission, PermissionTranslation>(b, p => p.Translations, t => t.PermissionId);
        b.Entity<PermissionCategory>().HasOne<PermissionLabel>().WithMany().HasForeignKey(c => c.PermissionLabelId);
        b.Entity<Permission>(e =>
        {
            e.HasIndex(p => p.BackRouteName).IsUnique();
            e.HasOne<PermissionCategory>().WithMany().HasForeignKey(p => p.PermissionCategoryId);
        });
        b.Entity<RolePermission>(e =>
        {
            e.HasKey(rp => new { rp.RoleId, rp.PermissionId });
            e.HasOne<Role>().WithMany(r => r.Permissions).HasForeignKey(rp => rp.RoleId);
            e.HasOne<Permission>().WithMany().HasForeignKey(rp => rp.PermissionId);
        });
        b.Entity<Device>(e =>
        {
            e.HasIndex(d => d.DeviceToken).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(d => d.UserId);
        });
        b.Entity<Address>(e =>
        {
            Coordinates(e, a => a.Lat, a => a.Lng);
            e.HasOne<User>().WithMany().HasForeignKey(a => a.UserId);
            e.HasOne<Country>().WithMany().HasForeignKey(a => a.CountryId);
            e.HasOne<City>().WithMany().HasForeignKey(a => a.CityId);
        });
        b.Entity<PhoneChangeRequest>().HasOne<User>().WithMany().HasForeignKey(r => r.UserId);
        b.Entity<Search>(e =>
        {
            e.HasIndex(s => s.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(s => s.UserId);
        });
    }

    private static void Geography(ModelBuilder b)
    {
        Translated<Country, CountryTranslation>(b, c => c.Translations, t => t.CountryId);
        Translated<City, CityTranslation>(b, c => c.Translations, t => t.CityId);
        Translated<District, DistrictTranslation>(b, d => d.Translations, t => t.DistrictId);
        b.Entity<Country>().Property(c => c.Area).HasColumnType("polygon");
        b.Entity<City>(e =>
        {
            e.Property(c => c.Area).HasColumnType("polygon");
            e.HasOne<Country>().WithMany(c => c.Cities).HasForeignKey(c => c.CountryId);
        });
        b.Entity<District>(e =>
        {
            e.Property(d => d.Area).HasColumnType("polygon");
            e.HasOne<City>().WithMany().HasForeignKey(d => d.CityId);
        });
    }

    private static void Catalogue(ModelBuilder b)
    {
        Translated<Category, CategoryTranslation>(b, c => c.Translations, t => t.CategoryId);
        b.Entity<Category>(e =>
        {
            e.HasQueryFilter(c => c.DeletedAt == null);
            e.HasOne<Category>().WithMany().HasForeignKey(c => c.ParentId);
        });
        b.Entity<CategoryFeature>(e =>
        {
            e.HasKey(x => new { x.CategoryId, x.FeatureId });
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId);
            e.HasOne<Feature>().WithMany().HasForeignKey(x => x.FeatureId);
        });
        b.Entity<CategorySize>(e =>
        {
            e.HasKey(x => new { x.CategoryId, x.SizeId });
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId);
            e.HasOne<Size>().WithMany().HasForeignKey(x => x.SizeId);
        });
        b.Entity<ProviderCategory>(e =>
        {
            e.HasKey(x => new { x.ProviderUserId, x.CategoryId });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ProviderUserId);
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId);
        });
        Translated<Color, ColorTranslation>(b, c => c.Translations, t => t.ColorId);
        Translated<Size, SizeTranslation>(b, s => s.Translations, t => t.SizeId);
        Translated<Feature, FeatureTranslation>(b, f => f.Translations, t => t.FeatureId);
        Translated<FeatureValue, FeatureValueTranslation>(b, v => v.Translations, t => t.FeatureValueId);
        b.Entity<FeatureValue>().HasOne<Feature>().WithMany(f => f.Values).HasForeignKey(v => v.FeatureId);
        Translated<Product, ProductTranslation>(b, p => p.Translations, t => t.ProductId);
        b.Entity<Product>(e =>
        {
            e.HasQueryFilter(p => p.DeletedAt == null);
            e.HasIndex(p => p.OwnerProviderUserId);
            e.HasIndex(p => p.RevisionOfProductId);
            e.HasOne<User>().WithMany().HasForeignKey(p => p.OwnerProviderUserId);
            e.HasOne<Product>().WithMany().HasForeignKey(p => p.RevisionOfProductId);
            e.HasOne<User>().WithMany().HasForeignKey(p => p.ReviewedByUserId);
        });
        b.Entity<ProductVariant>(e =>
        {
            e.HasQueryFilter(v => v.DeletedAt == null);
            e.HasOne<Product>().WithMany(p => p.Variants).HasForeignKey(v => v.ProductId);
            e.HasOne<Color>().WithMany().HasForeignKey(v => v.ColorId);
            e.HasOne<Size>().WithMany().HasForeignKey(v => v.SizeId);
        });
        b.Entity<ProductImage>(e =>
        {
            e.HasOne<Product>().WithMany(p => p.Images).HasForeignKey(i => i.ProductId);
            e.HasOne<ProductVariant>().WithMany().HasForeignKey(i => i.ProductVariantId);
        });
        b.Entity<ProductCategory>(e =>
        {
            e.HasKey(x => new { x.ProductId, x.CategoryId });
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
            e.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId);
        });
        b.Entity<ProviderListing>(e =>
        {
            e.HasIndex(l => new { l.ProviderUserId, l.ProductId }).IsUnique();
            e.HasIndex(l => l.ProductId);
            e.HasOne<User>().WithMany().HasForeignKey(l => l.ProviderUserId);
            e.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId);
        });
        b.Entity<ProviderListingVariant>(e =>
        {
            e.HasIndex(v => new { v.ProviderListingId, v.ProductVariantId }).IsUnique();
            e.Property(v => v.Percentage).HasPrecision(5, 2);
            e.Property(v => v.RateAvg).HasPrecision(3, 2);
            e.Property(v => v.Version).IsConcurrencyToken();
            e.HasOne<ProviderListing>().WithMany(l => l.Variants).HasForeignKey(v => v.ProviderListingId);
            e.HasOne<ProductVariant>().WithMany().HasForeignKey(v => v.ProductVariantId);
        });
        b.Entity<Rating>(e =>
        {
            e.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId);
            e.HasOne<User>().WithMany().HasForeignKey(r => r.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(r => r.ProviderUserId);
            e.HasOne<ProviderListingVariant>().WithMany().HasForeignKey(r => r.ProviderListingVariantId);
            e.HasOne<RateTitle>().WithMany().HasForeignKey(r => r.RateTitleId);
            e.Property(r => r.Rate).HasPrecision(3, 2);
        });
        b.Entity<RatingImage>().HasOne<Rating>().WithMany(r => r.Images).HasForeignKey(i => i.RatingId);
        Translated<RateTitle, RateTitleTranslation>(b, r => r.Translations, t => t.RateTitleId);
    }

    private static void Commerce(ModelBuilder b)
    {
        b.Entity<Cart>(e =>
        {
            e.HasIndex(c => c.UserId).IsUnique();
            e.HasIndex(c => c.GuestToken).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(c => c.UserId);
        });
        b.Entity<CartItem>(e =>
        {
            e.HasIndex(i => new { i.CartId, i.ProviderListingVariantId }).IsUnique();
            e.HasOne<Cart>().WithMany(c => c.Items).HasForeignKey(i => i.CartId);
            e.HasOne<ProviderListingVariant>().WithMany().HasForeignKey(i => i.ProviderListingVariantId);
        });
        b.Entity<Favourite>(e =>
        {
            e.HasIndex(f => new { f.UserId, f.ProviderListingVariantId }).IsUnique();
            e.HasIndex(f => new { f.GuestToken, f.ProviderListingVariantId }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(f => f.UserId);
            e.HasOne<ProviderListingVariant>().WithMany().HasForeignKey(f => f.ProviderListingVariantId);
        });
        b.Entity<Coupon>(e =>
        {
            e.HasIndex(c => c.Code).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(c => c.AddedByUserId);
        });
        b.Entity<CouponTarget>(e =>
        {
            e.HasKey(t => new { t.CouponId, t.TargetType, t.TargetId });
            e.HasOne<Coupon>().WithMany().HasForeignKey(t => t.CouponId);
        });
        b.Entity<CouponUser>(e =>
        {
            e.HasKey(u => new { u.CouponId, u.UserId });
            e.HasOne<Coupon>().WithMany().HasForeignKey(u => u.CouponId);
            e.HasOne<User>().WithMany().HasForeignKey(u => u.UserId);
        });
        b.Entity<CouponSegment>(e =>
        {
            e.HasKey(s => new { s.CouponId, s.Segment });
            e.HasOne<Coupon>().WithMany().HasForeignKey(s => s.CouponId);
        });
        b.Entity<CouponRedemption>(e =>
        {
            e.HasIndex(r => new { r.CouponId, r.CheckoutId }).IsUnique();
            e.HasIndex(r => new { r.CouponId, r.UserId });
            e.HasOne<Coupon>().WithMany().HasForeignKey(r => r.CouponId);
            e.HasOne<Checkout>().WithMany().HasForeignKey(r => r.CheckoutId);
            e.HasOne<User>().WithMany().HasForeignKey(r => r.UserId);
        });
        b.Entity<Checkout>(e =>
        {
            e.HasIndex(c => c.Code).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(c => c.UserId);
        });
        b.Entity<Order>(e =>
        {
            e.HasIndex(o => o.ReceiptCode).IsUnique();
            e.HasIndex(o => new { o.UserId, o.Status });
            e.HasIndex(o => new { o.ProviderUserId, o.Status });
            e.HasIndex(o => o.DeliveryAgentId);
            e.Property(o => o.VatPercentage).HasPrecision(5, 2);
            e.Property(o => o.AppPercentage).HasPrecision(5, 2);
            e.Property(o => o.Status).HasMaxLength(40);
            e.HasOne<Checkout>().WithMany(c => c.Orders).HasForeignKey(o => o.CheckoutId);
            e.HasOne<User>().WithMany().HasForeignKey(o => o.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(o => o.ProviderUserId);
            e.HasOne<Address>().WithMany().HasForeignKey(o => o.AddressId);
            e.HasOne<RejectReason>().WithMany().HasForeignKey(o => o.RejectReasonId);
            e.HasOne<DeliveryAgent>().WithMany().HasForeignKey(o => o.DeliveryAgentId);
        });
        b.Entity<Checkout>().HasOne<Order>().WithMany().HasForeignKey(c => c.RepresentativeOrderId);
        b.Entity<OrderItem>(e =>
        {
            e.HasOne<Order>().WithMany(o => o.Items).HasForeignKey(i => i.OrderId);
            e.HasOne<ProviderListingVariant>().WithMany().HasForeignKey(i => i.ProviderListingVariantId);
        });
        b.Entity<OrderStatusHistory>(e =>
        {
            e.HasOne<Order>().WithMany(o => o.StatusHistory).HasForeignKey(h => h.OrderId);
            e.HasOne<User>().WithMany().HasForeignKey(h => h.ChangedByUserId);
        });
        b.Entity<RejectReason>().HasOne<Category>().WithMany().HasForeignKey(r => r.CategoryId);
        Translated<RejectReason, RejectReasonTranslation>(b, r => r.Translations, t => t.RejectReasonId);
        b.Entity<OrderReturn>(e =>
        {
            e.HasIndex(r => r.OrderId).IsUnique();
            e.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId);
            e.HasOne<User>().WithMany().HasForeignKey(r => r.UserId);
        });
        b.Entity<ReturnItem>(e =>
        {
            e.HasOne<OrderReturn>().WithMany(r => r.Items).HasForeignKey(i => i.ReturnId);
            e.HasOne<OrderItem>().WithMany().HasForeignKey(i => i.OrderItemId);
        });
        b.Entity<ReturnImage>().HasOne<OrderReturn>().WithMany(r => r.Images).HasForeignKey(i => i.ReturnId);
        b.Entity<DeliveryAgent>().HasIndex(a => a.Phone).IsUnique();
    }

    private static void Money(ModelBuilder b)
    {
        b.Entity<Wallet>(e =>
        {
            e.HasIndex(w => w.UserId).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(w => w.UserId);
        });
        b.Entity<WalletTransaction>(e =>
        {
            e.HasOne<User>().WithMany().HasForeignKey(t => t.UserId);
            e.HasOne<Wallet>().WithMany().HasForeignKey(t => t.WalletId);
            e.HasOne<Order>().WithMany().HasForeignKey(t => t.OrderId);
            e.HasOne<Payment>().WithMany().HasForeignKey(t => t.PaymentId);
            e.HasOne<User>().WithMany().HasForeignKey(t => t.AddedByUserId);
        });
        b.Entity<Payment>(e =>
        {
            e.HasIndex(p => p.IdempotencyKey).IsUnique();
            e.HasIndex(p => new { p.GatewayProvider, p.GatewayReference }).IsUnique();
            e.Property(p => p.Currency).HasMaxLength(3);
            e.HasOne<Checkout>().WithMany().HasForeignKey(p => p.CheckoutId);
            e.HasOne<Order>().WithMany().HasForeignKey(p => p.OrderId);
            e.HasOne<Wallet>().WithMany().HasForeignKey(p => p.WalletId);
            e.HasOne<User>().WithMany().HasForeignKey(p => p.UserId);
        });
        b.Entity<PaymentAllocation>(e =>
        {
            e.HasIndex(a => new { a.PaymentId, a.OrderId }).IsUnique();
            e.HasOne<Payment>().WithMany(p => p.Allocations).HasForeignKey(a => a.PaymentId);
            e.HasOne<Order>().WithMany().HasForeignKey(a => a.OrderId);
        });
        b.Entity<PaymentEvent>(e =>
        {
            e.HasIndex(x => new { x.GatewayProvider, x.EventId }).IsUnique();
            e.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId);
        });
        b.Entity<Refund>(e =>
        {
            e.HasIndex(r => r.OperationKey).IsUnique();
            e.HasOne<Payment>().WithMany().HasForeignKey(r => r.PaymentId);
            e.HasOne<PaymentAllocation>().WithMany().HasForeignKey(r => r.PaymentAllocationId);
            e.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId);
            e.HasOne<OrderReturn>().WithMany().HasForeignKey(r => r.ReturnId);
        });
        b.Entity<VendorLedgerEntry>(e =>
        {
            e.HasIndex(x => x.SourceKey).IsUnique();
            e.HasIndex(x => x.ProviderUserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ProviderUserId);
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId);
            e.HasOne<OrderReturn>().WithMany().HasForeignKey(x => x.ReturnId);
            e.HasOne<VendorPayout>().WithMany().HasForeignKey(x => x.VendorPayoutId);
            e.HasOne<VendorLedgerEntry>().WithMany().HasForeignKey(x => x.ReversesEntryId);
        });
        b.Entity<VendorPayout>(e =>
        {
            e.HasOne<User>().WithMany().HasForeignKey(p => p.ProviderUserId);
            e.HasOne<User>().WithMany().HasForeignKey(p => p.RecordedByUserId);
        });
        b.Entity<CashCollection>(e =>
        {
            e.HasOne<Order>().WithMany().HasForeignKey(c => c.OrderId);
            e.HasOne<DeliveryAgent>().WithMany().HasForeignKey(c => c.DeliveryAgentId);
            e.HasOne<User>().WithMany().HasForeignKey(c => c.RecordedByUserId);
            e.HasOne<CashCollection>().WithMany().HasForeignKey(c => c.CorrectsCollectionId);
        });
        b.Entity<Withdrawal>(e =>
        {
            e.HasOne<User>().WithMany().HasForeignKey(w => w.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(w => w.ReviewedByUserId);
        });
    }

    private static void Content(ModelBuilder b)
    {
        Translated<ContentBlock, ContentBlockTranslation>(b, c => c.Translations, t => t.ContentBlockId);
        Translated<Slider, SliderTranslation>(b, s => s.Translations, t => t.SliderId);
        b.Entity<Slider>(e =>
        {
            e.HasOne<Category>().WithMany().HasForeignKey(s => s.CategoryId);
            e.HasOne<User>().WithMany().HasForeignKey(s => s.ProviderUserId);
        });
        b.Entity<Setting>().HasIndex(s => s.Key).IsUnique();
        b.Entity<Contact>().HasOne<User>().WithMany().HasForeignKey(c => c.UserId);
        b.Entity<Notification>(e =>
        {
            e.HasIndex(n => n.Uuid).IsUnique();
            e.HasIndex(n => new { n.UserId, n.ReadAt });
            e.HasOne<User>().WithMany().HasForeignKey(n => n.UserId);
        });
        b.Entity<AuditLog>().HasOne<User>().WithMany().HasForeignKey(l => l.UserId);
    }

    private static void Translated<TParent, TTranslation>(
        ModelBuilder b,
        System.Linq.Expressions.Expression<Func<TParent, IEnumerable<TTranslation>?>> translations,
        System.Linq.Expressions.Expression<Func<TTranslation, object?>> parentKey)
        where TParent : Entity
        where TTranslation : Translation
    {
        b.Entity<TTranslation>(e =>
        {
            e.Property(t => t.Locale).HasMaxLength(8);
            e.HasOne<TParent>().WithMany(translations).HasForeignKey(parentKey);
        });
        var keyName = ((System.Linq.Expressions.MemberExpression)StripConvert(parentKey.Body)).Member.Name;
        b.Entity<TTranslation>().HasIndex(keyName, nameof(Translation.Locale)).IsUnique();
    }

    private static System.Linq.Expressions.Expression StripConvert(System.Linq.Expressions.Expression body) =>
        body is System.Linq.Expressions.UnaryExpression unary ? unary.Operand : body;

    private static void Coordinates<T>(
        EntityTypeBuilder<T> e,
        System.Linq.Expressions.Expression<Func<T, decimal?>> lat,
        System.Linq.Expressions.Expression<Func<T, decimal?>> lng)
        where T : class
    {
        e.Property(lat).HasPrecision(10, 7);
        e.Property(lng).HasPrecision(10, 7);
    }

    /// <summary>English plural of a snake_case name (address → addresses, category → categories, user → users).</summary>
    internal static string Plural(string name) =>
        name.EndsWith('s') || name.EndsWith('x') || name.EndsWith("ch", StringComparison.Ordinal) || name.EndsWith("sh", StringComparison.Ordinal)
            ? name + "es"
            : name.Length > 1 && name[^1] == 'y' && !"aeiou".Contains(name[^2], StringComparison.Ordinal)
                ? name[..^1] + "ies"
                : name + "s";

    /// <summary>PascalCase → snake_case.</summary>
    internal static string Snake(string name)
    {
        var b = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0)
            {
                b.Append('_');
            }

            b.Append(char.ToLowerInvariant(name[i]));
        }

        return b.ToString();
    }
}
