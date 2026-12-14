using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Ewan.Application.Orders;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Infrastructure.Seeding;

/// <summary>
/// R-02: fills the new schema with a realistic, internally consistent simulation (spec FR-004…FR-007). Every random choice
/// comes from one <see cref="Random"/> seeded by <see cref="SeedOptions.Seed"/>, and every time from
/// <see cref="SeedOptions.Origin"/>, so the same options always produce the same rows.
/// </summary>
public sealed partial class SimulationSeeder
{
    /// <summary>Test-only password of every seeded account (documented; never a real credential).</summary>
    public const string DemoPassword = "Ewan-Demo-2026!";

    private const decimal VatPercentage = 15m;
    private const decimal AppPercentage = 10m;
    private const string SaudiCode = "966";

    private static readonly DateTime SeedNow = SeedOptions.Origin.AddDays(30);
    private static readonly string[] PayTypes = ["card", "cash", "wallet", "tabby", "tamara"];
    private static readonly string[] Cancelled = ["client_cancel", "provider_reject", "provider_cancel"];
    private static readonly string[] Lifecycle = ["pending", "preparing", "exit_from_the_store", "in_the_way", "delivered", "finished"];

    /// <summary>Final statuses in rotation; delivered/finished weighted so the accounting has history.</summary>
    private static readonly string[] StatusCycle =
    [
        "finished", "delivered", "pending", "finished", "preparing", "in_the_way", "finished", "exit_from_the_store",
        "client_cancel", "delivered", "finished", "provider_reject", "finished", "provider_cancel",
    ];

    private readonly AppDbContext _db;
    private readonly SeedOptions _options;
    private readonly Random _random;
    private readonly string _passwordHash;

    private readonly List<City> _cities = [];
    private readonly List<User> _clients = [];
    private readonly List<User> _providers = [];
    private readonly Dictionary<string, User> _staff = [];
    private readonly Dictionary<long, Address> _addressOf = [];
    private readonly Dictionary<long, Wallet> _walletOf = [];
    private readonly List<long> _leafCategories = [];
    private readonly Dictionary<long, List<ProviderListingVariant>> _listingsOf = [];
    private readonly Dictionary<long, (Product Product, ProductVariant Variant)> _variantOfListing = [];
    private readonly List<DeliveryAgent> _agents = [];
    private readonly List<RejectReason> _clientReasons = [];
    private readonly List<RejectReason> _providerReasons = [];
    private readonly List<RateTitle> _rateTitles = [];

    /// <summary>
    /// G-07 (C17): the order limit of every seeded catalogue variant and store listing variant. The provider product form
    /// requires it, so a NULL on the catalogue variant blocked saving any seeded product.
    /// </summary>
    internal const int OrderLimit = 5;
    private readonly List<Color> _colors = [];
    private readonly List<Size> _sizes = [];
    private readonly List<(DateTime At, long WalletId, string Type, decimal Amount, long? OrderId, Payment? Payment, string? Reference)> _walletEvents = [];
    private Coupon _welcome = null!;
    // Alternative catalogue (null = the original simulation data).
    private readonly BuildingCatalog? _catalog;
    private readonly SeedTexts _texts;
    private readonly Dictionary<string, long> _categoryBySlug = [];

    private SimulationSeeder(AppDbContext db, SeedOptions options)
    {
        _db = db;
        _options = options;
        _catalog = options.Catalog == SeedOptions.BuildingCatalogName ? BuildingCatalog.Load() : null;
        _texts = _catalog?.Texts.ToSeedTexts() ?? new SeedTexts();
        _random = new Random(options.Seed);
        _passwordHash = BCrypt.Net.BCrypt.HashPassword(DemoPassword, Salt(new Random(options.Seed ^ 0x5EED)));
    }

    /// <summary>Drops the database, applies the migrations and seeds it.</summary>
    public static async Task<SeedReport> ResetAndSeedAsync(string connectionString, SeedOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var watch = Stopwatch.StartNew();
        await using var db = CreateContext(connectionString);
        await db.Database.EnsureDeletedAsync(cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
        var report = await new SimulationSeeder(db, options).RunAsync(cancellationToken);
        return report with { Elapsed = watch.Elapsed };
    }

    /// <summary>Applies pending migrations and seeds an empty database; refuses one that already has users.</summary>
    public static async Task<SeedReport> SeedEmptyAsync(string connectionString, SeedOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var watch = Stopwatch.StartNew();
        await using var db = CreateContext(connectionString);
        await db.Database.MigrateAsync(cancellationToken);
        var refusal = SeedGuard.RefuseNonEmpty(await db.Users.IgnoreQueryFilters().CountAsync(cancellationToken));
        if (refusal is not null)
        {
            throw new InvalidOperationException(refusal);
        }

        var report = await new SimulationSeeder(db, options).RunAsync(cancellationToken);
        return report with { Elapsed = watch.Elapsed };
    }

    private static AppDbContext CreateContext(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>();
        AppDbContextFactory.Configure(builder, connectionString).AddInterceptors(new TimestampInterceptor(new FixedClock(SeedNow)));
        return new AppDbContext(builder.Options);
    }

    private async Task<SeedReport> RunAsync(CancellationToken ct)
    {
        await ReferenceAsync(ct);
        await PermissionsAsync(ct);
        await PeopleAsync(ct);
        await CatalogueAsync(ct);
        await CouponsAsync(ct);
        await OrdersAsync(ct);
        await WalletsAsync(ct);
        await AccountingAsync(ct);
        await ExtrasAsync(ct);

        var counts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["users"] = await _db.Users.CountAsync(ct),
            ["products"] = await _db.Products.CountAsync(ct),
            ["provider_listing_variants"] = await _db.ProviderListingVariants.CountAsync(ct),
            ["checkouts"] = await _db.Checkouts.CountAsync(ct),
            ["orders"] = await _db.Orders.CountAsync(ct),
            ["payments"] = await _db.Payments.CountAsync(ct),
            ["vendor_ledger_entries"] = await _db.VendorLedgerEntries.CountAsync(ct),
            ["wallet_transactions"] = await _db.WalletTransactions.CountAsync(ct),
        };
        var logins = new List<DemoLogin>
        {
            Login("superadmin", _staff["superadmin"]),
            Login("admin", _staff["admin"]),
            Login("accountant", _staff["accountant"]),
            Login("provider", _providers[0]),
            Login("client", _clients[0]),
        };
        return new SeedReport(logins, counts, TimeSpan.Zero);
    }

    // ---------------------------------------------------------------- reference data

    private async Task ReferenceAsync(CancellationToken ct)
    {
        _db.Settings.AddRange(
            new Setting { Key = "vat_percentage", Value = Money(VatPercentage), Type = "number" },
            new Setting { Key = "app_percentage", Value = Money(AppPercentage), Type = "number" },
            new Setting { Key = "shipping_on", Value = "city", Type = "string" },
            new Setting { Key = "currency", Value = "SAR", Type = "string" },
            new Setting { Key = "min_provider_wallet", Value = "0", Type = "number" });

        foreach (var (name, phoneCode, shortName, digits, cities) in CountryRows())
        {
            // Laravel stores the bare dialling code (validation: numeric, 1-3 digits); show_phonecode carries the "+".
            var (nationality, continent) = SeedData.CountryFacts[shortName];
            var country = new Country { PhoneCode = phoneCode, ShortName = shortName, ShowPhoneCode = "+" + phoneCode, PhoneNumberLimit = digits, Continent = continent };
            country.Translations.Add(new CountryTranslation { Locale = "ar", Name = name.Ar, Nationality = nationality.Ar, Slug = shortName.ToLowerInvariant(), Currency = "ر.س" });
            country.Translations.Add(new CountryTranslation { Locale = "en", Name = name.En, Nationality = nationality.En, Slug = shortName.ToLowerInvariant(), Currency = "SAR" });
            foreach (var (ar, en, shipping) in cities)
            {
                var city = new City { ShortName = en[..3].ToUpperInvariant(), IsShipping = true, ShippingPrice = shipping };
                city.Translations.Add(new CityTranslation { Locale = "ar", Name = ar, Slug = Slug(en) });
                city.Translations.Add(new CityTranslation { Locale = "en", Name = en, Slug = Slug(en) });
                country.Cities.Add(city);
                _cities.Add(city);
            }

            _db.Countries.Add(country);
        }

        await _db.SaveChangesAsync(ct);
        foreach (var city in _cities)
        {
            foreach (var (ar, en) in DistrictsOf(city))
            {
                var district = new District { CityId = city.Id, ShortName = string.Concat(en.Split(' ').Select(w => w[0])) };
                district.Translations.Add(new DistrictTranslation { Locale = "ar", Name = ar, Slug = Slug(en) });
                district.Translations.Add(new DistrictTranslation { Locale = "en", Name = en, Slug = Slug(en) });
                _db.Districts.Add(district);
            }
        }

        foreach (var (slug, ar, en) in new[] { ("superadmin", "مدير النظام", "Super Admin"), ("admin", "مشرف", "Admin"), ("accountant", "محاسب", "Accountant") })
        {
            var role = new Role { Slug = slug };
            role.Translations.Add(new RoleTranslation { Locale = "ar", Name = ar });
            role.Translations.Add(new RoleTranslation { Locale = "en", Name = en });
            _db.Roles.Add(role);
        }

        AddReasons("client", _catalog is null ? SeedData.ClientRejectReasons : Pairs(_catalog.Texts.ClientRejectReasons), _clientReasons);
        AddReasons("provider", _catalog is null ? SeedData.ProviderRejectReasons : Pairs(_catalog.Texts.ProviderRejectReasons), _providerReasons);
        foreach (var (ar, en) in _catalog is null ? SeedData.RateTitles : Pairs(_catalog.Texts.RateTitles))
        {
            var title = new RateTitle();
            title.Translations.Add(new RateTitleTranslation { Locale = "ar", Name = ar });
            title.Translations.Add(new RateTitleTranslation { Locale = "en", Name = en });
            _rateTitles.Add(title);
            _db.RateTitles.Add(title);
        }

        foreach (var (ar, en, hex) in _catalog?.Colors.Select(c => (c.NameAr, c.NameEn, c.Hex)).ToArray() ?? SeedData.Colors)
        {
            var color = new Color { Hex = hex, Ordering = _colors.Count + 1 };
            color.Translations.Add(new ColorTranslation { Locale = "ar", Name = ar });
            color.Translations.Add(new ColorTranslation { Locale = "en", Name = en });
            _colors.Add(color);
            _db.Colors.Add(color);
        }

        foreach (var (ar, en) in _catalog?.Sizes.Select(s => (s.NameAr, s.NameEn)).ToArray() ?? SeedData.Sizes.Select(s => (s, s)).ToArray())
        {
            var size = new Size { Ordering = _sizes.Count + 1 };
            size.Translations.Add(new SizeTranslation { Locale = "ar", Name = ar, Tag = ar });
            size.Translations.Add(new SizeTranslation { Locale = "en", Name = en, Tag = en });
            _sizes.Add(size);
            _db.Sizes.Add(size);
        }

        var material = new Feature { Ordering = 1 };
        material.Translations.Add(new FeatureTranslation { Locale = "ar", Name = _catalog?.MaterialFeature.NameAr ?? "الخامة" });
        material.Translations.Add(new FeatureTranslation { Locale = "en", Name = _catalog?.MaterialFeature.NameEn ?? "Material" });
        foreach (var (ar, en) in _catalog is null ? [("قطن", "Cotton"), ("حرير", "Silk"), ("صوف", "Wool")] : Pairs(_catalog.MaterialFeature.Values.Values))
        {
            var value = new FeatureValue();
            value.Translations.Add(new FeatureValueTranslation { Locale = "ar", Name = ar });
            value.Translations.Add(new FeatureValueTranslation { Locale = "en", Name = en });
            material.Values.Add(value);
        }

        _db.Features.Add(material);

        var ordering = 0;
        foreach (var type in new[] { "about", "terms", "privacy" })
        {
            for (var i = 1; i <= 2; i++)
            {
                var block = new ContentBlock { Type = type, Ordering = ++ordering };
                var text = _catalog?.Texts.Content[type][i - 1];
                block.Translations.Add(new ContentBlockTranslation { Locale = "ar", Title = text?.TitleAr ?? $"{type} {i}", Desc = text?.DescAr ?? "نص تجريبي للمحاكاة.", ImageFile = $"seed/content/{type}-{i}-ar.jpg" });
                block.Translations.Add(new ContentBlockTranslation { Locale = "en", Title = text?.TitleEn ?? $"{type} {i}", Desc = text?.DescEn ?? "Simulation text.", ImageFile = $"seed/content/{type}-{i}-en.jpg" });
                _db.ContentBlocks.Add(block);
            }
        }

        for (var i = 0; i < _options.DeliveryAgents; i++)
        {
            var agent = new DeliveryAgent
            {
                Name = _texts.AgentNames[i % _texts.AgentNames.Count] + (i >= _texts.AgentNames.Count ? " " + (i + 1).ToString(CultureInfo.InvariantCulture) : ""),
                PhoneCode = SaudiCode,
                Phone = "58" + (1_000_000 + i).ToString("D7", CultureInfo.InvariantCulture),
                IsActive = i != _options.DeliveryAgents - 1 || _options.DeliveryAgents < 3,
                CreatedAt = SeedOptions.Origin.AddDays(-10),
            };
            _agents.Add(agent);
            _db.DeliveryAgents.Add(agent);
        }

        await _db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// R-03: the permission tree from the dashboard catalog (labels → categories = resources → permissions = keys) and the
    /// roles' grants: superadmin everything (it bypasses anyway), admin all but access management, accountant the money
    /// and order screens it needs.
    /// </summary>
    private async Task PermissionsAsync(CancellationToken ct)
    {
        var keys = Application.Authorization.DashboardPermissionCatalog.Default.Routes
            .Where(r => r.Key is not null).Select(r => r.Key!).Distinct().Order(StringComparer.Ordinal).ToList();
        var byResource = keys.GroupBy(k => k[..k.LastIndexOf('.')]).ToDictionary(g => g.Key, g => g.ToList());
        var permissions = new List<Permission>();
        var labelOrder = 0;
        foreach (var (labelKey, icon, ar, en, resources) in SeedData.PermissionLabels)
        {
            var label = new PermissionLabel { Key = labelKey, Icon = icon, Ordering = ++labelOrder };
            label.Translations.Add(new PermissionLabelTranslation { Locale = "ar", Name = ar });
            label.Translations.Add(new PermissionLabelTranslation { Locale = "en", Name = en });
            _db.PermissionLabels.Add(label);
            await _db.SaveChangesAsync(ct);
            var categoryOrder = 0;
            foreach (var resource in resources)
            {
                var category = new PermissionCategory { PermissionLabelId = label.Id, Key = resource, Icon = icon, Ordering = ++categoryOrder };
                var title = SeedData.ResourceTitle(resource);
                category.Translations.Add(new PermissionCategoryTranslation { Locale = "ar", Name = title.Ar });
                category.Translations.Add(new PermissionCategoryTranslation { Locale = "en", Name = title.En });
                _db.PermissionCategories.Add(category);
                await _db.SaveChangesAsync(ct);
                foreach (var key in byResource[resource])
                {
                    var action = key[(key.LastIndexOf('.') + 1)..];
                    var verb = SeedData.ActionTitle(action);
                    var permission = new Permission
                    {
                        PermissionCategoryId = category.Id,
                        BackRouteName = key,
                        FrontRouteName = key,
                        Icon = action == "index" ? "fa-list" : "fa-pen",
                        ShowInSideBar = action == "index",
                        IsControlPermission = action is "store" or "update" or "destroy" or "assign_delivery" or "payout",
                    };
                    permission.Translations.Add(new PermissionTranslation { Locale = "ar", Title = $"{verb.Ar} {title.Ar}" });
                    permission.Translations.Add(new PermissionTranslation { Locale = "en", Title = $"{verb.En} {title.En}" });
                    permissions.Add(permission);
                    _db.Permissions.Add(permission);
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        var unlabelled = byResource.Keys.Except(SeedData.PermissionLabels.SelectMany(l => l.Resources)).ToList();
        if (unlabelled.Count > 0)
        {
            throw new InvalidOperationException("Catalog resources without a permission label: " + string.Join(", ", unlabelled));
        }

        var roles = await _db.Roles.ToDictionaryAsync(r => r.Slug!, ct);
        var access = SeedData.PermissionLabels.Single(l => l.Key == "access").Resources.Append("managers").ToHashSet(StringComparer.Ordinal);
        foreach (var permission in permissions)
        {
            var resource = permission.BackRouteName[..permission.BackRouteName.LastIndexOf('.')];
            Grant(roles["superadmin"], permission);
            if (!access.Contains(resource))
            {
                Grant(roles["admin"], permission);
            }

            if (SeedData.AccountantKeys.Contains(permission.BackRouteName))
            {
                Grant(roles["accountant"], permission);
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    private void Grant(Role role, Permission permission) =>
        _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });

    private void AddReasons(string type, (string Ar, string En)[] names, List<RejectReason> into)
    {
        foreach (var (ar, en) in names)
        {
            var reason = new RejectReason { Type = type };
            reason.Translations.Add(new RejectReasonTranslation { Locale = "ar", Name = ar });
            reason.Translations.Add(new RejectReasonTranslation { Locale = "en", Name = en });
            into.Add(reason);
            _db.RejectReasons.Add(reason);
        }
    }

    // ---------------------------------------------------------------- people

    private async Task PeopleAsync(CancellationToken ct)
    {
        var roles = await _db.Roles.ToDictionaryAsync(r => r.Slug!, ct);
        var phone = 0;
        foreach (var slug in new[] { "superadmin", "admin", "accountant" })
        {
            var user = NewUser(AccountTypes.Staff, ("فريق", "Ewan"), (slug, slug), $"{slug}@ewan.test", ++phone, -200);
            user.RoleId = roles[slug].Id;
            _staff[slug] = user;
            _db.Users.Add(user);
        }

        // The building catalogue has fixed stores: one per main category, owning its products, whatever the scale.
        var providerCount = _catalog?.Stores.Count ?? _options.Providers;
        var stores = _catalog?.Stores.Select(s => (Ar: s.NameAr, En: s.NameEn)).ToArray() ?? SeedData.Stores;
        for (var i = 0; i < providerCount; i++)
        {
            var store = stores[i % stores.Length];
            var user = NewUser(AccountTypes.Provider, Pick(SeedData.FirstNames), Pick(SeedData.LastNames), $"provider{i + 1}@ewan.test", 1000 + i, -_random.Next(60, 300));
            var city = _cities[_random.Next(4)];
            user.Provider = new Provider
            {
                StoreName = (_catalog is null ? store.En : store.Ar) + (i >= stores.Length ? " " + (i + 1).ToString(CultureInfo.InvariantCulture) : ""),
                Email = user.Email,
                PhoneCode = SaudiCode,
                Phone = user.Phone,
                CityId = city.Id,
                CountryId = city.CountryId,
                Lat = 24.6m + (_random.Next(0, 2000) / 10_000m),
                Lng = 46.6m + (_random.Next(0, 2000) / 10_000m),
                LocationDescription = _texts.StoreLocation,
                IsOpen = i % 7 != 6,
                RegisterCompleteStep = 2, // Laravel's completed step (S-028 decision 3)
                ImageFile = _catalog?.Stores[i % _catalog.Stores.Count].Image ?? $"seed/providers/{i + 1}.jpg",
                HealthCertificateFile = $"seed/providers/{i + 1}-certificate.pdf",
                CreatedAt = user.CreatedAt,
            };
            if (_catalog is not null)
            {
                // Both dashboards show the user's name for a store, so it is set to the store name.
                user.FullName = user.Provider.StoreName;
            }

            _providers.Add(user);
            _db.Users.Add(user);
        }

        for (var i = 0; i < _options.Clients; i++)
        {
            var user = NewUser(AccountTypes.Client, Pick(SeedData.FirstNames), Pick(SeedData.LastNames), $"client{i + 1}@ewan.test", 100_000 + i, -_random.Next(1, 400));
            user.IsBanned = i == _options.Clients - 1;
            user.BanReason = user.IsBanned ? _texts.BanReason : null;
            _clients.Add(user);
            _db.Users.Add(user);
        }

        await _db.SaveChangesAsync(ct);

        foreach (var client in _clients)
        {
            var city = _cities[_random.Next(_cities.Count)];
            var address = new Address
            {
                UserId = client.Id,
                FullName = client.FullName,
                Name = _texts.HomeAddressName,
                PhoneCode = client.PhoneCode,
                Phone = client.Phone,
                CountryId = city.CountryId,
                CityId = city.Id,
                Lat = 24.5m + (_random.Next(0, 5000) / 10_000m),
                Lng = 46.5m + (_random.Next(0, 5000) / 10_000m),
                LocationDescription = _texts.BuildingPrefix + _random.Next(1, 90).ToString(CultureInfo.InvariantCulture),
                IsDefault = true,
                CreatedAt = client.CreatedAt,
            };
            _addressOf[client.Id] = address;
            _db.Addresses.Add(address);
            _db.Devices.Add(new Device { UserId = client.Id, DeviceToken = "seed-device-" + client.Id.ToString(CultureInfo.InvariantCulture), Type = client.Id % 2 == 0 ? "android" : "ios", CreatedAt = client.CreatedAt });
        }

        foreach (var user in _clients.Concat(_providers))
        {
            var wallet = new Wallet { UserId = user.Id, CreatedAt = user.CreatedAt };
            _walletOf[user.Id] = wallet;
            _db.Wallets.Add(wallet);
        }

        await _db.SaveChangesAsync(ct);
    }

    private User NewUser(string type, (string Ar, string En) first, (string Ar, string En) last, string email, int number, int createdDaysFromOrigin)
    {
        var english = number % 2 == 0;
        return new User
        {
            AccountType = type,
            FullName = english ? $"{first.En} {last.En}" : $"{first.Ar} {last.Ar}",
            Email = email,
            PhoneCode = SaudiCode,
            Phone = "5" + (10_000_000 + number).ToString("D8", CultureInfo.InvariantCulture),
            Password = _passwordHash,
            Locale = english ? "en" : "ar",
            Gender = number % 3 == 0 ? "female" : "male",
            IsActive = true,
            PhoneVerifiedAt = SeedOptions.Origin.AddDays(createdDaysFromOrigin).AddMinutes(5),
            IsAllowNotification = number % 5 != 0,
            LastLoginAt = SeedOptions.Origin.AddDays(_random.Next(0, 30)),
            CountryId = _cities[0].CountryId,
            CreatedAt = SeedOptions.Origin.AddDays(createdDaysFromOrigin),
        };
    }

    // ---------------------------------------------------------------- catalogue

    private async Task CatalogueAsync(CancellationToken ct)
    {
        if (_catalog is not null)
        {
            await BuildingCatalogueAsync(_catalog, ct);
            return;
        }

        var ordering = 0;
        var leafNames = new List<KeyValuePair<Category, (string Ar, string En, bool Clothing)>>();
        foreach (var (parentName, children) in SeedData.Categories)
        {
            // The save rule and the dashboard read colour/size from the root (G-04 C9): the main category carries the
            // flags when any child is a clothing one; leaves carry none, their sizes and features stay linked to them.
            var parent = NewCategory(parentName, ++ordering, haveColorAndSize: children.Any(child => IsClothing(parentName, child)));
            _db.Categories.Add(parent);
            await _db.SaveChangesAsync(ct);
            foreach (var child in children)
            {
                var clothing = IsClothing(parentName, child);
                var leaf = NewCategory(child, ++ordering, haveColorAndSize: false);
                leaf.ParentId = parent.Id;
                leafNames.Add(new(leaf, (child.Ar, child.En, clothing)));
                _db.Categories.Add(leaf);
            }
        }

        await _db.SaveChangesAsync(ct);
        var features = await _db.Features.Select(f => f.Id).ToListAsync(ct);
        var featureValues = await _db.FeatureValues.OrderBy(v => v.Id).Select(v => v.Id).ToListAsync(ct);
        foreach (var (leaf, (_, _, clothing)) in leafNames)
        {
            _leafCategories.Add(leaf.Id);
            if (clothing)
            {
                _db.CategoryFeatures.Add(new CategoryFeature { CategoryId = leaf.Id, FeatureId = features[0] });
                _sizes.ForEach(s => _db.CategorySizes.Add(new CategorySize { CategoryId = leaf.Id, SizeId = s.Id }));
            }
        }

        // Admin catalogue products, then each provider's own product.
        var catalogue = new List<(Product Product, long CategoryId)>();
        var productNumber = 0;
        foreach (var (leaf, names) in leafNames)
        {
            for (var i = 0; i < _options.ProductsPerCategory; i++)
            {
                catalogue.Add((NewProduct(names, ++productNumber, ownerProviderId: null, featureValues), leaf.Id));
            }
        }

        var leaves = leafNames;
        var providerCategories = new Dictionary<long, List<long>>();
        for (var p = 0; p < _providers.Count; p++)
        {
            var first = leaves[(p * 2) % leaves.Count];
            var second = leaves[((p * 2) + 1) % leaves.Count];
            providerCategories[_providers[p].Id] = [first.Key.Id, second.Key.Id];
            // Laravel: one main category per provider (provider_categories) plus its sub-categories (category_provider).
            _db.ProviderCategories.Add(new ProviderCategory { ProviderUserId = _providers[p].Id, CategoryId = first.Key.ParentId!.Value });
            _db.ProviderCategories.Add(new ProviderCategory { ProviderUserId = _providers[p].Id, CategoryId = first.Key.Id });
            _db.ProviderCategories.Add(new ProviderCategory { ProviderUserId = _providers[p].Id, CategoryId = second.Key.Id });
            catalogue.Add((NewProduct(first.Value, ++productNumber, _providers[p].Id, featureValues), first.Key.Id));
        }

        catalogue.ForEach(c => _db.Products.Add(c.Product));
        await _db.SaveChangesAsync(ct);
        catalogue.ForEach(c => _db.ProductCategories.Add(new ProductCategory { ProductId = c.Product.Id, CategoryId = c.CategoryId }));

        await AddRevisionsAsync(catalogue.Where(c => c.Product.OwnerProviderUserId != null).Select(c => c.Product).ToList(), ct);
        await DemoListingsAsync(catalogue, providerCategories, ct);
    }

    private async Task AddRevisionsAsync(List<Product> owned, CancellationToken ct)
    {
        // Pending edits are revision rows (R-01 §7.1): two pending, one rejected.
        for (var i = 0; i < Math.Min(3, owned.Count); i++)
        {
            var original = owned[i];
            var revision = new Product
            {
                OwnerProviderUserId = original.OwnerProviderUserId,
                RevisionOfProductId = original.Id,
                VerificationStatus = i < 2 ? "pending" : "rejected",
                RejectedReason = i < 2 ? null : _texts.ProductRejectReason,
                ReviewedByUserId = i < 2 ? null : _staff["admin"].Id,
                ReviewedAt = i < 2 ? null : SeedOptions.Origin.AddDays(20),
                Code = original.Code + "-R",
                CreatedAt = SeedOptions.Origin.AddDays(15 + i),
            };
            foreach (var t in original.Translations)
            {
                revision.Translations.Add(new ProductTranslation { Locale = t.Locale, Name = t.Name + (t.Locale == "ar" ? " (تعديل)" : " (edit)"), Desc = t.Desc, Slug = t.Slug + "-edit" });
            }

            foreach (var v in original.Variants)
            {
                revision.Variants.Add(new ProductVariant { ColorId = v.ColorId, SizeId = v.SizeId, Features = v.Features, Quantity = v.Quantity, Price = v.Price + 10m, LimitNum = OrderLimit, Code = v.Code + "-R", CreatedAt = revision.CreatedAt });
            }

            _db.Products.Add(revision);
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task DemoListingsAsync(List<(Product Product, long CategoryId)> catalogue, Dictionary<long, List<long>> providerCategories, CancellationToken ct)
    {
        // Provider listings: what clients buy.
        var byCategory = catalogue.GroupBy(c => c.CategoryId).ToDictionary(g => g.Key, g => g.Select(c => c.Product).ToList());
        foreach (var provider in _providers)
        {
            var products = providerCategories[provider.Id].SelectMany(c => byCategory[c])
                .Where(p => p.OwnerProviderUserId == null || p.OwnerProviderUserId == provider.Id)
                .Take(8).ToList();
            var variants = new List<ProviderListingVariant>();
            foreach (var product in products)
            {
                var listing = new ProviderListing { ProviderUserId = provider.Id, ProductId = product.Id, CreatedAt = provider.CreatedAt.AddDays(3) };
                foreach (var variant in product.Variants)
                {
                    var price = OrderMath.Round(variant.Price * (_random.Next(95, 111) / 100m));
                    var offer = _random.Next(100) < 20;
                    var listed = new ProviderListingVariant
                    {
                        ProductVariantId = variant.Id,
                        Quantity = _random.Next(5, 80),
                        Price = price,
                        IsOffer = offer,
                        PriceAfter = offer ? OrderMath.Round(price * 0.85m) : null,
                        Percentage = offer ? 15m : null,
                        LimitNum = OrderLimit,
                        Code = variant.Code + "-P" + provider.Id.ToString(CultureInfo.InvariantCulture),
                        CreatedAt = listing.CreatedAt,
                    };
                    listing.Variants.Add(listed);
                    variants.Add(listed);
                }

                _db.ProviderListings.Add(listing);
            }

            await _db.SaveChangesAsync(ct);
            _listingsOf[provider.Id] = variants;
            var variantsById = products.SelectMany(p => p.Variants.Select(v => (Product: p, Variant: v))).ToDictionary(x => x.Variant.Id);
            variants.ForEach(listed => _variantOfListing[listed.Id] = variantsById[listed.ProductVariantId]);
        }
    }

    /// <summary>The demo seed's clothing rule: everything but perfumes and toys is sold by colour and size.</summary>
    private static bool IsClothing((string Ar, string En) parent, (string Ar, string En) child) =>
        !parent.En.StartsWith("Perfumes", StringComparison.Ordinal) && child.En != "Toys";

    private static Category NewCategory((string Ar, string En) name, int ordering, bool haveColorAndSize)
    {
        var category = new Category { ImageFile = $"seed/categories/{Slug(name.En)}.jpg", ProviderAddProduct = true, HaveColor = haveColorAndSize, HaveSize = haveColorAndSize, Ordering = ordering, CreatedAt = SeedOptions.Origin.AddDays(-300) };
        category.Translations.Add(new CategoryTranslation { Locale = "ar", Name = name.Ar, Slug = Slug(name.En) });
        category.Translations.Add(new CategoryTranslation { Locale = "en", Name = name.En, Slug = Slug(name.En) });
        return category;
    }

    /// <summary>G-07 (C17): titles are seeded best first (Excellent, Good, Poor): 5 stars → the first, each star less → the next.</summary>
    private RateTitle TitleFor(int stars) => _rateTitles[Math.Clamp(5 - stars, 0, _rateTitles.Count - 1)];

    private Product NewProduct((string Ar, string En, bool Clothing) category, int number, long? ownerProviderId, List<long> featureValues)
    {
        var adjective = Pick(SeedData.ProductAdjectives);
        var code = "PRD-" + number.ToString("D5", CultureInfo.InvariantCulture);
        var product = new Product
        {
            OwnerProviderUserId = ownerProviderId,
            VerificationStatus = "verified",
            ReviewedAt = SeedOptions.Origin.AddDays(-30),
            Code = code,
            CreatedAt = SeedOptions.Origin.AddDays(-_random.Next(31, 200)),
        };
        product.Translations.Add(new ProductTranslation { Locale = "ar", Name = $"{category.Ar} {adjective.Ar} {number}", Desc = "منتج للمحاكاة.", Slug = $"{Slug(category.En)}-{number}" });
        product.Translations.Add(new ProductTranslation { Locale = "en", Name = $"{adjective.En} {category.En} {number}", Desc = "Simulation product.", Slug = $"{Slug(category.En)}-{number}" });
        var basePrice = _random.Next(49, 500);
        var combos = category.Clothing ? _random.Next(2, 4) : 1;
        for (var v = 0; v < combos; v++)
        {
            product.Variants.Add(new ProductVariant
            {
                ColorId = category.Clothing ? _colors[(number + v) % _colors.Count].Id : null,
                SizeId = category.Clothing ? _sizes[v % _sizes.Count].Id : null,
                Features = category.Clothing ? $"[{featureValues[number % featureValues.Count]}]" : null,
                Quantity = _random.Next(10, 200),
                Price = basePrice + (v * 10),
                OfferPrice = _random.Next(100) < 15 ? OrderMath.Round((basePrice + (v * 10)) * 0.9m) : null,
                LimitNum = OrderLimit,
                Code = $"{code}-{v + 1}",
                CreatedAt = product.CreatedAt,
            });
        }

        for (var i = 1; i <= 2; i++)
        {
            product.Images.Add(new ProductImage { Option = "product", File = $"seed/products/{code}-{i}.jpg", Sort = i, CreatedAt = product.CreatedAt });
        }

        return product;
    }

    // ---------------------------------------------------------------- coupons

    private async Task CouponsAsync(CancellationToken ct)
    {
        var admin = _staff["admin"].Id;
        _welcome = new Coupon { Code = "WELCOME10", DiscountType = "percentage", DiscountAmount = 10m, MaxDiscount = 50m, MaxUsedNum = 1000, MaxUsedForUser = 1, StartAt = SeedOptions.Origin, EndAt = SeedOptions.Origin.AddDays(60), Audience = "everyone", AddedByUserId = admin, CreatedAt = SeedOptions.Origin };
        var vip = new Coupon { Code = "VIP50", DiscountType = "value", DiscountAmount = 50m, MaxUsedNum = 50, MaxUsedForUser = 1, StartAt = SeedOptions.Origin, EndAt = SeedOptions.Origin.AddDays(60), Audience = "users", AddedByUserId = admin, CreatedAt = SeedOptions.Origin };
        var newCustomers = new Coupon { Code = "NEW15", DiscountType = "percentage", DiscountAmount = 15m, MaxDiscount = 75m, MaxUsedNum = 500, MaxUsedForUser = 1, AdditionOptions = "free_shipping", Audience = "segments", AddedByUserId = admin, CreatedAt = SeedOptions.Origin };
        var categories = new Coupon { Code = _texts.CategoryCoupon, DiscountType = "percentage", DiscountAmount = 20m, MaxDiscount = 100m, MaxUsedNum = 200, MaxUsedForUser = 2, ApplyCouponOn = "special_categories", Audience = "everyone", AddedByUserId = admin, CreatedAt = SeedOptions.Origin };
        var expired = new Coupon { Code = "OLD5", DiscountType = "value", DiscountAmount = 5m, MaxUsedNum = 10, MaxUsedForUser = 1, EndAt = SeedOptions.Origin.AddDays(-1), IsActive = false, Audience = "everyone", AddedByUserId = admin, CreatedAt = SeedOptions.Origin.AddDays(-60) };
        _db.Coupons.AddRange(_welcome, vip, newCustomers, categories, expired);
        await _db.SaveChangesAsync(ct);

        foreach (var client in _clients.Take(3))
        {
            _db.CouponUsers.Add(new CouponUser { CouponId = vip.Id, UserId = client.Id, NotifiedAt = SeedOptions.Origin.AddHours(1) });
        }

        _db.CouponSegments.Add(new CouponSegment { CouponId = newCustomers.Id, Segment = "new_customers" });
        foreach (var category in _leafCategories.Take(2))
        {
            _db.CouponTargets.Add(new CouponTarget { CouponId = categories.Id, TargetType = "category", TargetId = category });
        }

        await _db.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- orders, payments, deliveries

    private async Task OrdersAsync(CancellationToken ct)
    {
        var welcomeUsers = new List<long>();
        var orderIndex = 0;
        var accountant = _staff["accountant"].Id;
        for (var c = 0; c < _options.Checkouts; c++)
        {
            var client = _clients[_random.Next(_clients.Count - 1)];
            var address = _addressOf[client.Id];
            var city = _cities.First(x => x.Id == address.CityId);
            var created = SeedOptions.Origin.AddDays(_random.Next(0, 27)).AddHours(_random.Next(2, 14)).AddMinutes(_random.Next(0, 60));
            var payType = PayTypes[c % PayTypes.Length];
            var online = payType != "cash";
            var abandoned = online && c % 10 == 3;
            var providers = Distinct(_providers, _random.Next(100) < 25 ? 2 : 1);
            var checkout = new Checkout { UserId = client.Id, Code = "CHK-" + (c + 1).ToString("D6", CultureInfo.InvariantCulture), CreatedAt = created };

            var drafts = new List<(Order Order, List<OrderItem> Items)>();
            foreach (var provider in providers)
            {
                var items = new List<OrderItem>();
                foreach (var listed in Distinct(_listingsOf[provider.Id], _random.Next(1, 4)))
                {
                    var (product, variant) = _variantOfListing[listed.Id];
                    var quantity = _random.Next(1, 4);
                    var price = listed.IsOffer ? listed.PriceAfter!.Value : listed.Price;
                    items.Add(new OrderItem
                    {
                        ProviderListingVariantId = listed.Id,
                        ProductData = JsonSerializer.Serialize(new { name_ar = product.Translations[0].Name, name_en = product.Translations[1].Name, color_id = variant.ColorId, size_id = variant.SizeId, image = $"seed/products/{product.Code}-1.jpg" }),
                        MainPrice = listed.Price,
                        Price = price,
                        HaveOffer = listed.IsOffer,
                        Quantity = quantity,
                        TotalPrice = price * quantity,
                        CreatedAt = created,
                    });
                }

                var order = new Order
                {
                    UserId = client.Id,
                    ProviderUserId = provider.Id,
                    AddressId = address.Id,
                    AddressData = JsonSerializer.Serialize(new { address.FullName, address.Phone, city = city.Translations[1].Name, address.LocationDescription }),
                    PayType = payType,
                    VatPercentage = VatPercentage,
                    AppPercentage = AppPercentage,
                    ShippingPrice = OrderMath.Round(city.ShippingPrice * 0.75m),
                    Status = abandoned ? "pending" : StatusCycle[orderIndex % StatusCycle.Length],
                    ReceiptCode = ReceiptCode(orderIndex),
                    CreatedAt = created,
                };
                orderIndex++;
                items.ForEach(order.Items.Add);
                drafts.Add((order, items));
            }

            // WELCOME10 once per client, on roughly every sixth checkout; split by item share (R-01 §7.10).
            var discount = 0m;
            if (c % 6 == 0 && !welcomeUsers.Contains(client.Id) && !abandoned)
            {
                var itemsSum = drafts.Sum(d => d.Items.Sum(i => i.TotalPrice));
                discount = Math.Min(OrderMath.Round(itemsSum * _welcome.DiscountAmount / 100m), _welcome.MaxDiscount!.Value);
                welcomeUsers.Add(client.Id);
                var remaining = discount;
                for (var i = 0; i < drafts.Count; i++)
                {
                    var share = i == drafts.Count - 1 ? remaining : OrderMath.Round(discount * drafts[i].Items.Sum(x => x.TotalPrice) / itemsSum);
                    drafts[i].Order.Discount = share;
                    remaining -= share;
                }
            }

            foreach (var (order, items) in drafts)
            {
                var totals = OrderMath.Totals(items.Sum(i => i.TotalPrice), order.Discount, order.ShippingPrice, VatPercentage);
                order.ItemsTotal = totals.ItemsTotal;
                order.VatPrice = totals.VatPrice;
                order.Total = totals.Total;
                order.AppPrice = Math.Round(AppPercentage * totals.Total / 100, 2, MidpointRounding.AwayFromZero);
                ApplyLifecycle(order, created);
                order.IsPayment = (online && !abandoned) || (!online && order.DeliveredAt != null) ? "paid" : "not_paid";
                checkout.Orders.Add(order);
            }

            _db.Checkouts.Add(checkout);
            await _db.SaveChangesAsync(ct);
            checkout.RepresentativeOrderId = checkout.Orders[0].Id;
            if (discount > 0m)
            {
                _db.CouponRedemptions.Add(new CouponRedemption { CouponId = _welcome.Id, CheckoutId = checkout.Id, UserId = client.Id, Discount = discount, CreatedAt = created });
                _welcome.NumOfUsed++;
            }

            if (online)
            {
                await PayAsync(checkout, client, payType, abandoned, created, ct);
            }
            else
            {
                foreach (var order in checkout.Orders.Where(o => o.DeliveredAt != null))
                {
                    _db.CashCollections.Add(new CashCollection
                    {
                        OrderId = order.Id,
                        ExpectedAmount = order.Total,
                        CollectedAmount = order.Total,
                        DeliveryAgentId = order.DeliveryAgentId,
                        CollectedAt = order.DeliveredAt!.Value.AddHours(2),
                        RecordedByUserId = accountant,
                        CreatedAt = order.DeliveredAt!.Value.AddHours(3),
                    });
                }
            }

            await _db.SaveChangesAsync(ct);
        }
    }

    /// <summary>Status history along the lifecycle, delivery assignment and confirmation, cancellation reason.</summary>
    private void ApplyLifecycle(Order order, DateTime created)
    {
        var path = Cancelled.Contains(order.Status)
            ? (order.Status == "provider_cancel" ? new[] { "pending", "preparing", order.Status } : ["pending", order.Status])
            : Lifecycle[..(Array.IndexOf(Lifecycle, order.Status) + 1)];
        var at = created;
        var withAgent = _random.Next(100) < 70;
        foreach (var status in path)
        {
            order.StatusHistory.Add(new OrderStatusHistory { Status = status, ChangedByUserId = status is "pending" or "client_cancel" ? order.UserId : order.ProviderUserId, CreatedAt = at });
            if (status == "exit_from_the_store" && withAgent)
            {
                order.DeliveryAgentId = _agents[_random.Next(_agents.Count)].Id;
                order.AssignedAt = at;
            }

            if (status == "delivered")
            {
                order.DeliveredAt = at;
                order.ReceiptConfirmedAt = order.DeliveryAgentId is null ? null : at;
            }

            at = at.AddHours(_random.Next(2, 20));
        }

        if (Cancelled.Contains(order.Status))
        {
            var reason = order.Status == "client_cancel" ? _clientReasons[_random.Next(_clientReasons.Count)] : _providerReasons[_random.Next(_providerReasons.Count)];
            order.RejectReasonId = reason.Id;
            order.RejectReason = reason.Translations[1].Name;
        }

        order.UpdatedAt = at;
    }

    /// <summary>One payment per checkout (R-01 §8.1 checkout scope when it has several orders); cancelled orders refunded.</summary>
    private async Task PayAsync(Checkout checkout, User client, string method, bool abandoned, DateTime at, CancellationToken ct)
    {
        var amount = checkout.Orders.Sum(o => o.Total);
        var gateway = method switch { "card" => "moyasar", "wallet" => null, _ => method };
        var several = checkout.Orders.Count > 1;
        var payment = new Payment
        {
            Purpose = several ? "checkout" : "order",
            CheckoutId = checkout.Id,
            OrderId = several ? null : checkout.Orders[0].Id,
            WalletId = method == "wallet" ? _walletOf[client.Id].Id : null,
            UserId = client.Id,
            Method = method,
            Amount = amount,
            Status = abandoned ? "failed" : "captured",
            Scope = abandoned ? null : (several ? "checkout" : "order"),
            GatewayProvider = gateway,
            GatewayReference = gateway is null ? null : $"seed-{gateway}-{checkout.Code}",
            IdempotencyKey = $"seed:{checkout.Code}",
            GatewayResponse = gateway is null ? null : JsonSerializer.Serialize(new { id = $"seed-{gateway}-{checkout.Code}", status = abandoned ? "failed" : "paid", amount }),
            CapturedAt = abandoned ? null : at.AddMinutes(1),
            CreatedAt = at,
        };
        if (!abandoned)
        {
            checkout.Orders.ForEach(o => payment.Allocations.Add(new PaymentAllocation { OrderId = o.Id, Amount = o.Total, CreatedAt = at.AddMinutes(1) }));
        }

        _db.Payments.Add(payment);
        await _db.SaveChangesAsync(ct);
        if (abandoned)
        {
            return;
        }

        if (method == "wallet")
        {
            _walletEvents.Add((at.AddMinutes(1), _walletOf[client.Id].Id, "purchase", amount, checkout.Orders[0].Id, payment, null));
        }

        foreach (var order in checkout.Orders.Where(o => Cancelled.Contains(o.Status)))
        {
            var cancelledAt = order.StatusHistory[^1].CreatedAt.AddMinutes(30);
            _db.Refunds.Add(new Refund
            {
                PaymentId = payment.Id,
                PaymentAllocationId = payment.Allocations.Single(a => a.OrderId == order.Id).Id,
                OrderId = order.Id,
                Amount = order.Total,
                Reason = order.RejectReason,
                Status = "succeeded",
                OperationKey = $"seed:refund:order:{order.Id}",
                GatewayRefundId = gateway is null ? null : $"seed-refund-{order.Id}",
                CreatedAt = cancelledAt,
            });
            if (method == "wallet")
            {
                _walletEvents.Add((cancelledAt, _walletOf[client.Id].Id, "refund", order.Total, order.Id, null, null));
            }
        }
    }

    // ---------------------------------------------------------------- wallets

    private async Task WalletsAsync(CancellationToken ct)
    {
        var card = 0;
        foreach (var client in _clients)
        {
            var wallet = _walletOf[client.Id];
            var spent = _walletEvents.Where(e => e.WalletId == wallet.Id && e.Type == "purchase").Sum(e => e.Amount);
            if (spent == 0m && client.Id % 3 != 0)
            {
                continue;
            }

            var topUp = OrderMath.Round(spent + _random.Next(1, 6) * 100m);
            var at = SeedOptions.Origin.AddHours(-2);
            var payment = new Payment
            {
                Purpose = "wallet_topup",
                WalletId = wallet.Id,
                UserId = client.Id,
                Method = "card",
                Amount = topUp,
                Status = "captured",
                Scope = "wallet_topup",
                GatewayProvider = "moyasar",
                GatewayReference = $"seed-topup-{++card}",
                IdempotencyKey = $"seed:topup:{card}",
                CapturedAt = at,
                CreatedAt = at,
            };
            _db.Payments.Add(payment);
            _walletEvents.Add((at, wallet.Id, "charge", topUp, null, payment, payment.GatewayReference));
        }

        // Provider deposit wallets (R-01 §8.6): top-ups and withdrawals, unchanged from today.
        for (var i = 0; i < _providers.Count; i++)
        {
            var provider = _providers[i];
            var wallet = _walletOf[provider.Id];
            var deposit = (i + 2) * 250m;
            _walletEvents.Add((SeedOptions.Origin.AddDays(1), wallet.Id, "charge", deposit, null, null, $"seed-deposit-{provider.Id}"));
            var status = (i % 3) switch { 0 => "accepted", 1 => "pending", _ => "rejected" };
            var amount = OrderMath.Round(deposit * 0.4m);
            _db.Withdrawals.Add(new Withdrawal
            {
                UserId = provider.Id,
                Amount = amount,
                BankData = JsonSerializer.Serialize(new { bank = _texts.BankName, iban = "SA00SEED" + provider.Id.ToString("D16", CultureInfo.InvariantCulture) }),
                Status = status,
                ReviewedByUserId = status == "pending" ? null : _staff["accountant"].Id,
                Note = status == "rejected" ? _texts.WithdrawalRejectNote : null,
                CreatedAt = SeedOptions.Origin.AddDays(10),
            });
            if (status == "accepted")
            {
                _walletEvents.Add((SeedOptions.Origin.AddDays(11), wallet.Id, "withdrawal", amount, null, null, null));
            }
        }

        await _db.SaveChangesAsync(ct);
        foreach (var group in _walletEvents.OrderBy(e => e.At).ThenBy(e => e.WalletId).GroupBy(e => e.WalletId))
        {
            var wallet = _db.Wallets.Local.First(w => w.Id == group.Key);
            var balance = 0m;
            foreach (var e in group)
            {
                var after = e.Type is "charge" or "refund" ? balance + e.Amount : balance - e.Amount;
                _db.WalletTransactions.Add(new WalletTransaction
                {
                    UserId = wallet.UserId,
                    WalletId = wallet.Id,
                    Type = e.Type,
                    BalanceBefore = balance,
                    BalanceAfter = after,
                    Amount = e.Amount,
                    TransactionId = e.Reference,
                    OrderId = e.OrderId,
                    PaymentId = e.Payment?.Id,
                    CreatedAt = e.At,
                });
                balance = after;
            }

            wallet.Balance = balance;
            await _db.SaveChangesAsync(ct);
        }
    }

    // ---------------------------------------------------------------- accounting

    private async Task AccountingAsync(CancellationToken ct)
    {
        var delivered = await _db.Orders.Include(o => o.Items).Where(o => o.DeliveredAt != null).OrderBy(o => o.Id).ToListAsync(ct);
        var sales = new Dictionary<long, (VendorLedgerEntry Sale, VendorLedgerEntry Commission)>();
        foreach (var order in delivered)
        {
            var sale = new VendorLedgerEntry { ProviderUserId = order.ProviderUserId, Type = "sale", Amount = order.ItemsTotal, OrderId = order.Id, SourceKey = $"order:{order.Id}:sale", CreatedAt = order.DeliveredAt!.Value };
            var commission = new VendorLedgerEntry { ProviderUserId = order.ProviderUserId, Type = "commission", Amount = -OrderMath.Commission(order.ItemsTotal, order.AppPercentage), OrderId = order.Id, SourceKey = $"order:{order.Id}:commission", CreatedAt = order.DeliveredAt!.Value };
            _db.VendorLedgerEntries.AddRange(sale, commission);
            sales[order.Id] = (sale, commission);
        }

        await _db.SaveChangesAsync(ct);

        // Returns on finished orders: pending, accepted (reverses the recognised sale and commission), rejected.
        var finished = delivered.Where(o => o.Status == "finished").Take(3).ToList();
        for (var i = 0; i < finished.Count; i++)
        {
            var order = finished[i];
            var item = order.Items[0];
            var status = i switch { 0 => "pending", 1 => "accepted", _ => "rejected" };
            var returned = new OrderReturn { OrderId = order.Id, UserId = order.UserId, Reason = _texts.ReturnReasons[i % _texts.ReturnReasons.Count], Status = status, CreatedAt = order.DeliveredAt!.Value.AddDays(1) };
            returned.Items.Add(new ReturnItem { OrderItemId = item.Id, Quantity = 1, ReturnedPrice = item.Price, Status = status, CreatedAt = returned.CreatedAt });
            returned.Images.Add(new ReturnImage { File = $"seed/returns/{order.Id}-1.jpg", Sort = 1, CreatedAt = returned.CreatedAt });
            _db.Returns.Add(returned);
            await _db.SaveChangesAsync(ct);
            if (status != "accepted")
            {
                continue;
            }

            var (sale, commission) = sales[order.Id];
            var at = returned.CreatedAt.AddDays(1);
            _db.VendorLedgerEntries.AddRange(
                new VendorLedgerEntry { ProviderUserId = order.ProviderUserId, Type = "sale_reversal", Amount = -item.Price, OrderId = order.Id, ReturnId = returned.Id, ReversesEntryId = sale.Id, SourceKey = $"return:{returned.Id}:sale", CreatedAt = at },
                new VendorLedgerEntry { ProviderUserId = order.ProviderUserId, Type = "commission_reversal", Amount = OrderMath.Commission(item.Price, order.AppPercentage), OrderId = order.Id, ReturnId = returned.Id, ReversesEntryId = commission.Id, SourceKey = $"return:{returned.Id}:commission", CreatedAt = at });
            var allocation = await _db.PaymentAllocations.FirstOrDefaultAsync(a => a.OrderId == order.Id, ct);
            if (allocation is not null)
            {
                _db.Refunds.Add(new Refund { PaymentId = allocation.PaymentId, PaymentAllocationId = allocation.Id, OrderId = order.Id, ReturnId = returned.Id, Amount = item.Price, Reason = returned.Reason, Status = "succeeded", OperationKey = $"seed:refund:return:{returned.Id}", CreatedAt = at });
            }

            await _db.SaveChangesAsync(ct);
        }

        // Payouts: the accountant pays out part of each provider's earned balance.
        var balances = await _db.VendorLedgerEntries.GroupBy(e => e.ProviderUserId).Select(g => new { g.Key, Balance = g.Sum(e => e.Amount) }).OrderBy(x => x.Key).ToListAsync(ct);
        foreach (var balance in balances.Where(b => b.Balance > 0m))
        {
            var payout = new VendorPayout { ProviderUserId = balance.Key, Amount = OrderMath.Round(balance.Balance * 0.6m), Method = "bank_transfer", Reference = $"seed-payout-{balance.Key}", RecordedByUserId = _staff["accountant"].Id, Note = _texts.PayoutNote, CreatedAt = SeedOptions.Origin.AddDays(29) };
            _db.VendorPayouts.Add(payout);
            await _db.SaveChangesAsync(ct);
            _db.VendorLedgerEntries.Add(new VendorLedgerEntry { ProviderUserId = balance.Key, Type = "payout", Amount = -payout.Amount, VendorPayoutId = payout.Id, SourceKey = $"payout:{payout.Id}", CreatedAt = payout.CreatedAt });
        }

        await _db.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- carts, ratings, content, notifications

    private async Task ExtrasAsync(CancellationToken ct)
    {
        var allListed = _listingsOf.OrderBy(x => x.Key).SelectMany(x => x.Value).ToList();
        foreach (var client in _clients.Take(Math.Max(1, _clients.Count * 2 / 5)))
        {
            var cart = new Cart { UserId = client.Id, CreatedAt = SeedOptions.Origin.AddDays(28) };
            foreach (var listed in Distinct(allListed, _random.Next(1, 4)))
            {
                cart.Items.Add(new CartItem { ProviderListingVariantId = listed.Id, Quantity = _random.Next(1, 3), CreatedAt = cart.CreatedAt });
            }

            _db.Carts.Add(cart);
            foreach (var listed in Distinct(allListed, _random.Next(0, 4)))
            {
                _db.Favourites.Add(new Favourite { UserId = client.Id, ProviderListingVariantId = listed.Id, CreatedAt = cart.CreatedAt });
            }
        }

        for (var g = 1; g <= 2; g++)
        {
            var guest = new Cart { GuestToken = $"seed-guest-{g}", CreatedAt = SeedOptions.Origin.AddDays(29) };
            guest.Items.Add(new CartItem { ProviderListingVariantId = allListed[g].Id, Quantity = 1, CreatedAt = guest.CreatedAt });
            _db.Carts.Add(guest);
        }

        var orders = await _db.Orders.Include(o => o.Items).OrderBy(o => o.Id).ToListAsync(ct);
        foreach (var order in orders.Where(o => o.Status == "finished").Where((_, i) => i % 2 == 0))
        {
            // G-07 (C17): the title follows the stars. The draw that used to pick the title is still made, so every other
            // seeded value, id and image path stays as before.
            _ = _random.Next(_rateTitles.Count);
            var stars = _random.Next(3, 6);
            var rating = new Rating { OrderId = order.Id, UserId = order.UserId, ProviderUserId = order.ProviderUserId, ProviderListingVariantId = order.Items[0].ProviderListingVariantId, RateTitleId = TitleFor(stars).Id, Rate = stars, Emoji = _random.Next(1, 6), Review = _texts.RatingReviews[(int)(order.Id % _texts.RatingReviews.Count)], CreatedAt = order.DeliveredAt!.Value.AddDays(1) };
            if (order.Id % 4 == 0)
            {
                rating.Images.Add(new RatingImage { File = $"seed/ratings/{order.Id}.jpg", CreatedAt = rating.CreatedAt });
            }

            _db.Ratings.Add(rating);
        }

        foreach (var order in orders)
        {
            var bytes = new byte[16];
            _random.NextBytes(bytes);
            _db.Notifications.Add(new Notification
            {
                Uuid = new Guid(bytes),
                UserId = order.UserId,
                Type = "order_status",
                Data = JsonSerializer.Serialize(new { order_id = order.Id, status = order.Status, title_ar = "تحديث الطلب", title_en = "Order update" }),
                ReadAt = order.Id % 3 == 0 ? order.UpdatedAt.AddHours(1) : null,
                CreatedAt = order.UpdatedAt,
            });
        }

        var category = _leafCategories[0];
        if (_catalog is not null)
        {
            AddCatalogSliders(_catalog);
        }

        for (var i = 0; i < (_catalog is null ? 3 : 0); i++)
        {
            var slider = new Slider { Type = i == 2 ? "provider" : "category", CategoryId = i == 2 ? null : _leafCategories[i], ProviderUserId = i == 2 ? _providers[0].Id : null, Ordering = i + 1, CreatedAt = SeedOptions.Origin };
            slider.Translations.Add(new SliderTranslation { Locale = "ar", Title = "عروض الموسم", ImageFile = $"seed/sliders/{i + 1}-ar.jpg" });
            slider.Translations.Add(new SliderTranslation { Locale = "en", Title = "Season offers", ImageFile = $"seed/sliders/{i + 1}-en.jpg" });
            _db.Sliders.Add(slider);
        }

        for (var i = 0; i < 5; i++)
        {
            var client = _clients[i % _clients.Count];
            _db.Contacts.Add(new Contact { UserId = client.Id, FullName = client.FullName, Email = client.Email, Phone = client.Phone, Title = _texts.Contact.Title, Message = _texts.Contact.Message, ReadAt = i % 2 == 0 ? SeedOptions.Origin.AddDays(i + 1) : null, CreatedAt = SeedOptions.Origin.AddDays(i) });
            _db.Searches.Add(new Search { UserId = client.Id, Name = _catalog?.Categories[i % _catalog.Categories.Count].Children[0].NameAr ?? SeedData.Categories[i % SeedData.Categories.Length].Children[0].En, CreatedAt = SeedOptions.Origin.AddDays(i) });
        }

        _db.AuditLogs.Add(new AuditLog { UserId = _staff["superadmin"].Id, Action = "seed", Subject = "database", Details = $"Simulation seeded (scale {_options.Scale}, seed {_options.Seed}, category {category}).", CreatedAt = SeedNow });
        await _db.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- helpers

    private void AddCatalogSliders(BuildingCatalog catalog)
    {
        for (var i = 0; i < catalog.Sliders.Count; i++)
        {
            var data = catalog.Sliders[i];
            var toCategory = data.Type == "category";
            var store = catalog.Stores.Select(s => s.MainCategory).ToList().IndexOf(data.Target);
            var slider = new Slider { Type = data.Type, CategoryId = toCategory ? _categoryBySlug[data.Target] : null, ProviderUserId = toCategory ? null : _providers[store].Id, Ordering = i + 1, CreatedAt = SeedOptions.Origin };
            slider.Translations.Add(new SliderTranslation { Locale = "ar", Title = data.TitleAr, ImageFile = data.ImageAr });
            slider.Translations.Add(new SliderTranslation { Locale = "en", Title = data.TitleEn, ImageFile = data.ImageEn });
            _db.Sliders.Add(slider);
        }
    }

    private ((string Ar, string En) Name, string PhoneCode, string ShortName, int PhoneDigits, (string Ar, string En, decimal Shipping)[] Cities)[] CountryRows()
    {
        if (_catalog is null)
        {
            return SeedData.Countries;
        }

        var c = _catalog.Country;
        return [((c.NameAr, c.NameEn), c.PhoneCode, c.ShortName, c.PhoneDigits, c.Cities.Select(x => (x.NameAr, x.NameEn, x.ShippingPrice)).ToArray())];
    }

    // Cities are saved in the same order as in the catalogue.
    private (string Ar, string En)[] DistrictsOf(City city) =>
        _catalog is null ? SeedData.Districts : Pairs(_catalog.Country.Cities[_cities.IndexOf(city)].Districts);

    private static (string Ar, string En)[] Pairs(IEnumerable<CatalogName> names) => names.Select(n => (n.NameAr, n.NameEn)).ToArray();

    private List<T> Distinct<T>(List<T> source, int count)
    {
        var indexes = Enumerable.Range(0, source.Count).ToList();
        var picked = new List<T>();
        for (var i = 0; i < Math.Min(count, source.Count); i++)
        {
            var at = _random.Next(indexes.Count);
            picked.Add(source[indexes[at]]);
            indexes.RemoveAt(at);
        }

        return picked;
    }

    private (string Ar, string En) Pick((string Ar, string En)[] values) => values[_random.Next(values.Length)];

    /// <summary>8 characters, unique per order index (the last 4 encode it), the rest random — printed on the sheet and in the QR.</summary>
    private string ReceiptCode(int index)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var chars = new char[8];
        for (var i = 0; i < 4; i++)
        {
            chars[i] = alphabet[_random.Next(alphabet.Length)];
        }

        var n = index;
        for (var i = 7; i >= 4; i--)
        {
            chars[i] = alphabet[n % alphabet.Length];
            n /= alphabet.Length;
        }

        return new string(chars);
    }

    private static string Salt(Random random)
    {
        const string alphabet = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        var chars = new char[22];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = alphabet[random.Next(alphabet.Length)];
        }

        chars[^1] = '.';
        return "$2y$10$" + new string(chars);
    }

    private static DemoLogin Login(string role, User user) => new(role, user.PhoneCode, user.Phone, user.Email);

    private static string Slug(string text) => text.ToLowerInvariant().Replace("'", "", StringComparison.Ordinal).Replace(' ', '-').Replace("&", "and", StringComparison.Ordinal);

    private static string Money(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now, TimeSpan.Zero);
    }
}
