namespace Ewan.Domain.Model;

/// <summary>Every account that logs in (R-01 §3.1, §7.4–7.5). Profile fields are merged into the user row.</summary>
public class User : Entity, ISoftDeletable
{
    public string AccountType { get; set; } = AccountTypes.Client;

    public string FullName { get; set; } = "";

    public string? Email { get; set; }

    public string PhoneCode { get; set; } = "";

    public string Phone { get; set; } = "";

    public string? Password { get; set; }

    public string Locale { get; set; } = "en";

    public string? Gender { get; set; }

    public bool IsActive { get; set; }

    public bool IsBanned { get; set; }

    public string? BanReason { get; set; }

    public string? VerifiedCode { get; set; }

    public string? ResetCode { get; set; }

    public DateTime? PhoneVerifiedAt { get; set; }

    public DateTime? EmailVerifiedAt { get; set; }

    public string? AvatarFile { get; set; }

    public bool IsAllowNotification { get; set; } = true;

    public DateTime? LastLoginAt { get; set; }

    public long? CountryId { get; set; }

    public long? CityId { get; set; }

    /// <summary>A client's own location (Laravel <c>profiles.lat/lng</c>: FLOAT(8,4), so 4 decimals are kept).</summary>
    public double? Lat { get; set; }

    public double? Lng { get; set; }

    public string? LocationDescription { get; set; }

    /// <summary>The staff user's single role (R-01 §7.4).</summary>
    public long? RoleId { get; set; }

    public DateTime? DeletedAt { get; set; }

    public Role? Role { get; set; }

    public Provider? Provider { get; set; }
}

/// <summary>1:1 extension of a provider user: the store (R-01 §3.1).</summary>
public class Provider : Entity
{
    public long UserId { get; set; }

    public string? StoreName { get; set; }

    public string? Email { get; set; }

    public string? PhoneCode { get; set; }

    public string? Phone { get; set; }

    public long? CountryId { get; set; }

    public long? CityId { get; set; }

    public long? DistrictId { get; set; }

    public string? LocationInstruction { get; set; }

    public string? LocationDescription { get; set; }

    public decimal? Lat { get; set; }

    public decimal? Lng { get; set; }

    public bool IsOpen { get; set; } = true;

    public int RegisterCompleteStep { get; set; } = 1;

    public string? HealthCertificateFile { get; set; }

    /// <summary>Store image (was app_media option provider, images/providers/…; R-01 §7.3).</summary>
    public string? ImageFile { get; set; }

    public User User { get; set; } = null!;
}

public class Role : Entity
{
    public string? Slug { get; set; }

    public List<RoleTranslation> Translations { get; } = [];

    public List<RolePermission> Permissions { get; } = [];
}

public class RoleTranslation : Translation
{
    public long RoleId { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>Top level of the admin permission editor (R-01 §7.4).</summary>
public class PermissionLabel : Entity
{
    /// <summary>Stable key the admin editor shows (Laravel <c>permission_labels.key</c>).</summary>
    public string? Key { get; set; }

    public string? Icon { get; set; }

    public int Ordering { get; set; }

    public List<PermissionLabelTranslation> Translations { get; } = [];
}

public class PermissionLabelTranslation : Translation
{
    public long PermissionLabelId { get; set; }

    public string Name { get; set; } = "";
}

public class PermissionCategory : Entity
{
    public long PermissionLabelId { get; set; }

    /// <summary>Stable key the admin editor shows (Laravel <c>permission_categories.key</c>).</summary>
    public string? Key { get; set; }

    public string? Icon { get; set; }

    public int Ordering { get; set; }

    public List<PermissionCategoryTranslation> Translations { get; } = [];
}

public class PermissionCategoryTranslation : Translation
{
    public long PermissionCategoryId { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>A permission with the attributes the admin editor sends (R-01 §7.4); <see cref="BackRouteName"/> is enforced.</summary>
public class Permission : Entity
{
    public long PermissionCategoryId { get; set; }

    public string BackRouteName { get; set; } = "";

    public string? FrontRouteName { get; set; }

    public string? Icon { get; set; }

    public bool ShowInSideBar { get; set; }

    public bool IsControlPermission { get; set; }

    public List<PermissionTranslation> Translations { get; } = [];
}

public class PermissionTranslation : Translation
{
    public long PermissionId { get; set; }

    /// <summary>Laravel names this field <c>title</c> (permission resources).</summary>
    public string Title { get; set; } = "";
}

public class RolePermission
{
    public long RoleId { get; set; }

    public long PermissionId { get; set; }
}

public class Device : Entity
{
    public long UserId { get; set; }

    public string DeviceToken { get; set; } = "";

    /// <summary>ios, android, huawei.</summary>
    public string Type { get; set; } = "";
}

public class Address : Entity
{
    public long UserId { get; set; }

    public string? FullName { get; set; }

    public string? Name { get; set; }

    public string? PhoneCode { get; set; }

    public string? Phone { get; set; }

    public decimal? Lat { get; set; }

    public decimal? Lng { get; set; }

    public string? LocationDescription { get; set; }

    public string? Note { get; set; }

    public long? CountryId { get; set; }

    public long? CityId { get; set; }

    public string? PostalCode { get; set; }

    public bool IsDefault { get; set; }
}

public class PhoneChangeRequest : Entity
{
    public long UserId { get; set; }

    public string PhoneCode { get; set; } = "";

    public string Phone { get; set; } = "";

    public string Code { get; set; } = "";

    public DateTime? VerifiedAt { get; set; }
}

public class Search : Entity
{
    public long? UserId { get; set; }

    public string? GuestToken { get; set; }

    public string Name { get; set; } = "";
}
