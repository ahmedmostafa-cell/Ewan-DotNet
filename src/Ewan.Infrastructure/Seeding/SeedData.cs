namespace Ewan.Infrastructure.Seeding;

/// <summary>Curated bilingual vocabulary for realistic simulation data (ar, en).</summary>
internal static class SeedData
{
    public static readonly (string Ar, string En)[] FirstNames =
    [
        ("أحمد", "Ahmed"), ("محمد", "Mohammed"), ("فاطمة", "Fatimah"), ("نورة", "Noura"), ("خالد", "Khalid"),
        ("سارة", "Sarah"), ("عبدالله", "Abdullah"), ("ريم", "Reem"), ("يوسف", "Yousef"), ("لينا", "Lina"),
        ("عمر", "Omar"), ("هند", "Hind"), ("فيصل", "Faisal"), ("منى", "Mona"), ("سلمان", "Salman"), ("دانة", "Dana"),
    ];

    public static readonly (string Ar, string En)[] LastNames =
    [
        ("العتيبي", "Al-Otaibi"), ("القحطاني", "Al-Qahtani"), ("الشمري", "Al-Shammari"), ("الحربي", "Al-Harbi"),
        ("الزهراني", "Al-Zahrani"), ("الغامدي", "Al-Ghamdi"), ("الدوسري", "Al-Dosari"), ("المطيري", "Al-Mutairi"),
    ];

    public static readonly (string Ar, string En)[] Stores =
    [
        ("بيت الأزياء", "Fashion House"), ("ركن الأناقة", "Elegance Corner"), ("متجر النخبة", "Elite Store"),
        ("واحة التسوق", "Shopping Oasis"), ("دار الموضة", "Mode House"), ("لمسة فن", "Art Touch"), ("بوتيك الورد", "Rose Boutique"),
        ("عالم الأطفال", "Kids World"), ("مملكة الرياضة", "Sports Kingdom"), ("بيت العطور", "Perfume House"),
    ];

    /// <summary>(country ar, en, phone code, short name, phone digits) with its cities (ar, en, shipping price).</summary>
    public static readonly Dictionary<string, ((string Ar, string En) Nationality, string Continent)> CountryFacts = new(StringComparer.Ordinal)
    {
        ["SA"] = (("سعودي", "Saudi"), "asia"),
        ["EG"] = (("مصري", "Egyptian"), "africa"),
    };

    public static readonly ((string Ar, string En) Name, string PhoneCode, string ShortName, int PhoneDigits, (string Ar, string En, decimal Shipping)[] Cities)[] Countries =
    [
        (("السعودية", "Saudi Arabia"), "966", "SA", 9,
            [("الرياض", "Riyadh", 25m), ("جدة", "Jeddah", 30m), ("الدمام", "Dammam", 30m), ("مكة المكرمة", "Makkah", 35m)]),
        (("مصر", "Egypt"), "20", "EG", 10, [("القاهرة", "Cairo", 40m), ("الإسكندرية", "Alexandria", 45m)]),
    ];

    public static readonly (string Ar, string En)[] Districts = [("حي النخيل", "Al Nakheel"), ("حي الروضة", "Al Rawdah"), ("حي العليا", "Al Olaya")];

    /// <summary>Parent categories with their children.</summary>
    public static readonly ((string Ar, string En) Parent, (string Ar, string En)[] Children)[] Categories =
    [
        (("ملابس نسائية", "Women's Clothing"), [("فساتين", "Dresses"), ("عبايات", "Abayas")]),
        (("ملابس رجالية", "Men's Clothing"), [("أثواب", "Thobes"), ("قمصان", "Shirts")]),
        (("أطفال", "Kids"), [("ملابس أطفال", "Kids' Wear"), ("ألعاب", "Toys")]),
        (("عطور وتجميل", "Perfumes & Beauty"), [("عطور", "Perfumes"), ("عناية", "Care")]),
    ];

    public static readonly (string Ar, string En)[] ProductAdjectives =
    [
        ("كلاسيكي", "Classic"), ("فاخر", "Luxury"), ("عصري", "Modern"), ("صيفي", "Summer"), ("شتوي", "Winter"), ("مطرز", "Embroidered"),
    ];

    public static readonly (string Ar, string En, string Hex)[] Colors =
    [
        ("أسود", "Black", "#000000"), ("أبيض", "White", "#FFFFFF"), ("أحمر", "Red", "#C0392B"), ("أزرق", "Blue", "#2E86C1"),
        ("أخضر", "Green", "#239B56"), ("بيج", "Beige", "#D5C4A1"),
    ];

    public static readonly string[] Sizes = ["S", "M", "L", "XL"];

    public static readonly (string Ar, string En)[] ClientRejectReasons = [("غيرت رأيي", "Changed my mind"), ("طلبت بالخطأ", "Ordered by mistake"), ("التوصيل متأخر", "Delivery too late")];

    public static readonly (string Ar, string En)[] ProviderRejectReasons = [("المنتج غير متوفر", "Out of stock"), ("خارج منطقة التغطية", "Outside coverage"), ("المتجر مغلق", "Store closed")];

    public static readonly (string Ar, string En)[] RateTitles = [("ممتاز", "Excellent"), ("جيد", "Good"), ("سيئ", "Poor")];

    public static readonly string[] AgentNames = ["Saeed", "Majed", "Hamad", "Turki", "Nasser", "Bandar", "Rakan", "Zayed"];

    /// <summary>Permission labels (sidebar groups) and the catalog resources under each (R-03).</summary>
    public static readonly (string Key, string Icon, string Ar, string En, string[] Resources)[] PermissionLabels =
    [
        ("settings", "fa-cog", "الإعدادات", "Settings", ["countries", "cities", "districts", "settings", "about", "terms", "privacy", "slider", "reject_reason", "rate_titles"]),
        ("catalogue", "fa-box", "الكتالوج", "Catalogue", ["category", "color", "size", "feature", "products"]),
        ("users", "fa-users", "المستخدمون", "Users", ["client", "provider", "users", "managers"]),
        ("orders", "fa-shopping-cart", "الطلبات", "Orders", ["orders", "delivery_agents", "return_orders", "rates", "coupon", "notifications"]),
        ("finance", "fa-wallet", "المالية", "Finance", ["wallet", "withdrawals", "accounting", "cash_collections"]),
        ("access", "fa-lock", "الصلاحيات", "Access", ["role", "permission", "permission_category", "permission_label"]),
    ];

    /// <summary>The accountant: orders and money, read-only except withdrawal decisions.</summary>
    public static readonly HashSet<string> AccountantKeys = new(StringComparer.Ordinal)
    {
        "orders.index", "orders.show", "delivery_agents.index", "delivery_agents.show", "return_orders.index", "return_orders.show", "rates.index", "client.index", "client.show",
        "provider.index", "provider.show", "wallet.index", "withdrawals.index", "withdrawals.show", "withdrawals.update", "accounting.index", "accounting.show", "accounting.payout", "cash_collections.index", "cash_collections.store", "cash_collections.update",
    };

    private static readonly Dictionary<string, (string Ar, string En)> Resources = new(StringComparer.Ordinal)
    {
        ["countries"] = ("الدول", "Countries"),
        ["cities"] = ("المدن", "Cities"),
        ["districts"] = ("الأحياء", "Districts"),
        ["settings"] = ("الإعدادات", "Settings"),
        ["about"] = ("من نحن", "About"),
        ["terms"] = ("الشروط", "Terms"),
        ["privacy"] = ("الخصوصية", "Privacy"),
        ["slider"] = ("البنرات", "Sliders"),
        ["reject_reason"] = ("أسباب الرفض", "Reject reasons"),
        ["rate_titles"] = ("عناوين التقييم", "Rating titles"),
        ["category"] = ("الأقسام", "Categories"),
        ["color"] = ("الألوان", "Colors"),
        ["size"] = ("المقاسات", "Sizes"),
        ["feature"] = ("الخصائص", "Features"),
        ["products"] = ("المنتجات", "Products"),
        ["client"] = ("العملاء", "Clients"),
        ["provider"] = ("المتاجر", "Providers"),
        ["users"] = ("المستخدمون", "Users"),
        ["managers"] = ("المشرفون", "Managers"),
        ["orders"] = ("الطلبات", "Orders"),
        ["delivery_agents"] = ("المندوبون", "Delivery men"),
        ["accounting"] = ("كشوف حسابات المتاجر", "Vendor statements"),
        ["cash_collections"] = ("التحصيل النقدي", "Cash collections"),
        ["return_orders"] = ("المرتجعات", "Returns"),
        ["rates"] = ("التقييمات", "Ratings"),
        ["coupon"] = ("الكوبونات", "Coupons"),
        ["notifications"] = ("الإشعارات", "Notifications"),
        ["wallet"] = ("المحافظ", "Wallets"),
        ["withdrawals"] = ("طلبات السحب", "Withdrawals"),
        ["role"] = ("الأدوار", "Roles"),
        ["permission"] = ("الصلاحيات", "Permissions"),
        ["permission_category"] = ("أقسام الصلاحيات", "Permission categories"),
        ["permission_label"] = ("مجموعات الصلاحيات", "Permission groups"),
    };

    public static (string Ar, string En) ResourceTitle(string resource) =>
        Resources.TryGetValue(resource, out var title) ? title : (resource, resource);

    public static (string Ar, string En) ActionTitle(string action) => action switch
    {
        "index" => ("عرض", "View"),
        "show" => ("تفاصيل", "Details of"),
        "store" => ("إضافة", "Add"),
        "update" => ("تعديل", "Edit"),
        "destroy" => ("حذف", "Delete"),
        "assign_delivery" => ("تعيين مندوب لـ", "Assign a delivery man to"),
        "payout" => ("تسجيل دفعة في", "Record a payout in"),
        "ban" => ("حظر وفك حظر", "Ban or unban"),
        _ => (action, action),
    };
}
