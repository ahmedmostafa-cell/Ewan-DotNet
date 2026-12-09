namespace Ewan.Domain.Model;

/// <summary>About / terms / privacy blocks (one table, <see cref="Type"/>); per-language image on the translation.</summary>
public class ContentBlock : Entity
{
    /// <summary>about, terms, privacy.</summary>
    public string Type { get; set; } = "";

    public int Ordering { get; set; }

    public List<ContentBlockTranslation> Translations { get; } = [];
}

public class ContentBlockTranslation : Translation
{
    public long ContentBlockId { get; set; }

    public string? Title { get; set; }

    public string? Desc { get; set; }

    public string? Slug { get; set; }

    public string? ImageFile { get; set; }
}

public class Slider : Entity
{
    /// <summary>provider, category.</summary>
    public string Type { get; set; } = "category";

    public long? CategoryId { get; set; }

    public long? ProviderUserId { get; set; }

    /// <summary>Product ids (JSON array).</summary>
    public string? ProductIds { get; set; }

    public bool IsActive { get; set; } = true;

    public int Ordering { get; set; }

    public List<SliderTranslation> Translations { get; } = [];
}

public class SliderTranslation : Translation
{
    public long SliderId { get; set; }

    public string? Title { get; set; }

    public string? Desc { get; set; }

    /// <summary>Laravel's translated <c>slug</c> (S-021: the dashboard sends, searches and prints it).</summary>
    public string? Slug { get; set; }

    public string? ImageFile { get; set; }
}

public class Setting : Entity
{
    public string Key { get; set; } = "";

    public string? Value { get; set; }

    /// <summary>string, number, boolean, json, file.</summary>
    public string Type { get; set; } = "string";
}

public class Contact : Entity
{
    public long? UserId { get; set; }

    public string? FullName { get; set; }

    public string? Email { get; set; }

    public string? PhoneCode { get; set; }

    public string? Phone { get; set; }

    public string? Title { get; set; }

    public string Message { get; set; } = "";

    public DateTime? ReadAt { get; set; }
}

/// <summary>User notifications; <see cref="Data"/> keeps the JSON shape the apps read.</summary>
public class Notification : Entity
{
    public Guid Uuid { get; set; }

    public long UserId { get; set; }

    public string Type { get; set; } = "";

    public string Data { get; set; } = "";

    public DateTime? ReadAt { get; set; }
}

public class AuditLog : Entity
{
    public long? UserId { get; set; }

    public string Action { get; set; } = "";

    public string? Subject { get; set; }

    public long? SubjectId { get; set; }

    public string? Details { get; set; }
}
