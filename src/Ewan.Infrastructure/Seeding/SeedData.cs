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
    public static readonly ((string Ar, string En) Name, string PhoneCode, string ShortName, int PhoneDigits, (string Ar, string En, decimal Shipping)[] Cities)[] Countries =
    [
        (("السعودية", "Saudi Arabia"), "+966", "SA", 9,
            [("الرياض", "Riyadh", 25m), ("جدة", "Jeddah", 30m), ("الدمام", "Dammam", 30m), ("مكة المكرمة", "Makkah", 35m)]),
        (("مصر", "Egypt"), "+20", "EG", 10, [("القاهرة", "Cairo", 40m), ("الإسكندرية", "Alexandria", 45m)]),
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
}
