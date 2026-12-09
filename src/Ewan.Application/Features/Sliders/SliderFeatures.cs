using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Ewan.Application.Errors;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.People;
using Ewan.Application.Features.Products;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ewan.Application.Features.Sliders;

/// <summary>One locale's slider text and image (Laravel's <c>name</c> is the new schema's <c>title</c>).</summary>
public sealed record DashboardSliderText(string? Name, string? Desc, string? Slug, string? ImageFile);

/// <summary>
/// A slider as the dashboard resources read it. <see cref="ProductIdsJson"/> is the stored <c>product_ids</c> JSON (Laravel's
/// <c>json</c> cast prints it back as sent: <c>["2"]</c> from a form, <c>[2]</c> from JSON).
/// </summary>
public sealed record DashboardSlider(
    long Id, string Type, long? CategoryId, long? ProviderUserId, string? ProductIdsJson, bool IsActive, int Ordering, DateTime CreatedAt,
    IReadOnlyDictionary<string, DashboardSliderText> Texts)
{
    public DashboardSliderText Text(string locale) => Texts.GetValueOrDefault(locale) ?? new DashboardSliderText(null, null, null, null);

    /// <summary><c>Product::whereIn('id', $this-&gt;product_ids)</c>: each id as MySQL compares it (a scalar is one id).</summary>
    public IReadOnlyList<long> ProductIds() => SliderJson.Ids(ProductIdsJson);

    internal static DashboardSlider From(Slider slider) => new(
        slider.Id, slider.Type, slider.CategoryId, slider.ProviderUserId, slider.ProductIds, slider.IsActive, slider.Ordering, slider.CreatedAt,
        slider.Translations.ToDictionary(t => t.Locale, t => new DashboardSliderText(t.Title, t.Desc, t.Slug, t.ImageFile), StringComparer.Ordinal));
}

/// <summary>Sliders with what their resources nest: the category tree and the <c>provider</c> users.</summary>
public sealed record DashboardSliders(IReadOnlyList<DashboardSlider> Items, CatalogData Catalog, IReadOnlyDictionary<long, ClientView> Users, long Total, int Page)
{
    /// <summary><c>paginate()</c>.</summary>
    public const int PerPage = 15;
}

/// <summary><c>index</c>: <c>keyword</c> over any locale's name/slug/desc, newest id first.</summary>
public sealed record DashboardSliderQuery(object? Keyword, int Page) : IRequest<DashboardSliders>;

/// <summary><c>findOrFail</c>.</summary>
public sealed record FindDashboardSlider(string Id) : IRequest<DashboardSliders>;

/// <summary>
/// Store (<see cref="Id"/> null) or update; <see cref="V2"/> is <c>V2/Dashboard/Slider/SliderController</c>, whose route
/// parameter is <c>{id}</c>, so <c>SliderRequest</c> sees no <c>slider</c> and applies the store rules to an update too.
/// </summary>
public sealed record SaveDashboardSlider(string? Id, IValidationData Input, string Locale, bool V2 = false) : IRequest<DashboardSliderSaved>;

/// <summary>A saved slider (<see cref="Sliders"/>) or, null, a 422 <c>fail</c> whose <c>messages</c> is <see cref="Failure"/> (a translation key).</summary>
public sealed record DashboardSliderSaved(DashboardSliders? Sliders, string? Failure);

public sealed record DeleteDashboardSlider(string Id) : IRequest<Unit>;

/// <summary>origin/release <c>Api/Dashboard/Slider/SliderController</c> and its V2 (S-021).</summary>
public sealed partial class DashboardSliderHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk, ILogger<DashboardSliderHandlers> logger) :
    IRequestHandler<DashboardSliderQuery, DashboardSliders>,
    IRequestHandler<FindDashboardSlider, DashboardSliders>,
    IRequestHandler<SaveDashboardSlider, DashboardSliderSaved>,
    IRequestHandler<DeleteDashboardSlider, Unit>
{
    public const string Folder = "sliders";

    private const string SomethingWentWrong = "dashboard.messages.something_went_wrong_please_try_again";

    /// <summary><c>SliderRequest::rules()</c>: <c>$status</c> is required unless the route has a <c>slider</c>.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update, object? type)
    {
        var status = update ? "nullable" : "required";
        var isCategory = Equals(type, "category");
        var rules = new List<KeyValuePair<string, string>>
        {
            new("ordering", status + "|unique"),
            new("is_active", "nullable|in:0,1"),
            new("category_id", "required_if:type,category|exists:categories,id"),
            new("product_ids", isCategory ? "required" : "nullable"),
            new("provider_id", (Equals(type, "provider") ? "required" : "nullable") + "|exists:users,id"),
            new("type", "required|in:provider,category"),
        };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new($"{locale}.name", status + "|string"));
            rules.Add(new($"{locale}.desc", "nullable|string"));
            rules.Add(new($"{locale}.slug", "nullable|string"));
            rules.Add(new($"{locale}.image", status + "|file"));
        }

        return rules;
    }

    public async ValueTask<DashboardSliders> Handle(DashboardSliderQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.Sliders.AsNoTracking();
        if (PhpInput.Truthy(request.Keyword))
        {
            var pattern = "%" + PhpInput.Text(request.Keyword) + "%";
            query = query.Where(s => s.Translations.Any(t => EF.Functions.Like(t.Title!, pattern) || EF.Functions.Like(t.Slug!, pattern) || EF.Functions.Like(t.Desc!, pattern)));
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var page = await query.Include(s => s.Translations).OrderByDescending(s => s.Id)
            .Skip((request.Page - 1) * DashboardSliders.PerPage).Take(DashboardSliders.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ViewsAsync(page.Select(DashboardSlider.From).ToList(), total, request.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardSliders> Handle(FindDashboardSlider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var slider = await FindAsync(request.Id, tracked: false, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        return await ViewsAsync([DashboardSlider.From(slider)], 1, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardSliderSaved> Handle(SaveDashboardSlider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;

        // The FormRequest validates before the controller runs; V2's update sees no {slider}: store rules, no ignored row.
        var update = request.Id is not null && !request.V2;
        long? ignore = update ? Key(request.Id!) : null;
        await LaravelValidator.ValidateAsync(input, Rules(update, input.Value("type")), request.Locale, cancellationToken,
            unique: async (_, value, _, ct) => !int.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ordering)
                                               || !await db.Sliders.AnyAsync(s => s.Ordering == ordering && s.Id != ignore, ct).ConfigureAwait(false),
            exists: (attribute, value, _, ct) => ExistsAsync(attribute, value, ct)).ConfigureAwait(false);

        Slider slider;
        if (request.Id is { } id)
        {
            slider = await FindAsync(id, tracked: true, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        }
        else
        {
            slider = new Slider();
            db.Sliders.Add(slider);
        }

        // Inside Laravel's try: V2 refuses products that are not verified. S-021 decision 3: without product ids (a
        // provider slider) Laravel's whereIn(null) was a TypeError (500); the check is skipped instead.
        if (request.V2 && input.Value("product_ids") is { } sent && await UnverifiedAsync(SliderJson.Ids(SliderJson.Encode(sent)), cancellationToken).ConfigureAwait(false))
        {
            return new DashboardSliderSaved(null, "dashboard.messages.product_not_verified");
        }

        if (!Apply(slider, input, request.Id is not null))
        {
            return new DashboardSliderSaved(null, SomethingWentWrong);
        }

        var replaced = new List<string>();
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            Translate(slider, locale, input, replaced);
        }

        // Files are stored first and old ones removed only after the save (S-016 FR-007b).
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        replaced.ForEach(Remove);

        var view = DashboardSlider.From(slider);
        if (request.Id is null)
        {
            // store answers the created model as held in memory: is_active is only what was sent (absent prints false).
            view = view with { IsActive = input.Value("is_active") is { } active && PhpInput.Truthy(active) };
        }

        return new DashboardSliderSaved(await ViewsAsync([view], 1, 1, cancellationToken).ConfigureAwait(false), null);
    }

    public async ValueTask<Unit> Handle(DeleteDashboardSlider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var slider = await FindAsync(request.Id, tracked: true, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        var files = slider.Translations.Select(t => t.ImageFile).OfType<string>().ToList();
        db.Sliders.Remove(slider);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        files.ForEach(Remove);
        return Unit.Value;
    }

    /// <summary>
    /// <c>$request-&gt;safe()-&gt;except('image')</c> onto the row; update also clears the other target (<c>product_ids</c> for a
    /// provider slider, <c>provider_id</c> otherwise). False = the insert MySQL would refuse (a non-integer ordering).
    /// </summary>
    private static bool Apply(Slider slider, IValidationData input, bool update)
    {
        if (input.Has("ordering"))
        {
            switch (input.Value("ordering"))
            {
                case null:
                    slider.Ordering = 0;
                    break;
                case var value when int.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ordering):
                    slider.Ordering = ordering;
                    break;
                default:
                    return false;
            }
        }

        if (input.Value("is_active") is { } active)
        {
            slider.IsActive = PhpInput.Truthy(active);
        }

        if (input.Has("category_id"))
        {
            slider.CategoryId = PhpInput.IntVal(input.Value("category_id")); // exists (not nullable) refused a null
        }

        if (input.Has("provider_id"))
        {
            slider.ProviderUserId = input.Value("provider_id") is { } provider ? PhpInput.IntVal(provider) : null;
        }

        if (input.Has("product_ids"))
        {
            slider.ProductIds = input.Value("product_ids") is { } ids ? SliderJson.Encode(ids) : null;
        }

        var type = PhpInput.Text(input.Value("type"));
        slider.Type = type;
        if (update)
        {
            if (type == "provider")
            {
                slider.ProductIds = null;
            }
            else
            {
                slider.ProviderUserId = null;
            }
        }

        return true;
    }

    /// <summary>The translated attributes of one locale's input block; <c>SliderObserver::saved</c> replaces its image.</summary>
    private void Translate(Slider slider, string locale, IValidationData input, List<string> replaced)
    {
        var translation = slider.Translations.FirstOrDefault(t => t.Locale == locale);
        if (translation is null)
        {
            translation = new SliderTranslation { Locale = locale };
            slider.Translations.Add(translation);
        }

        if (input.Has($"{locale}.name"))
        {
            translation.Title = input.Value($"{locale}.name") is { } name ? PhpInput.Text(name) : null;
        }

        if (input.Has($"{locale}.desc"))
        {
            translation.Desc = input.Value($"{locale}.desc") is { } desc ? PhpInput.Text(desc) : null;
        }

        if (input.Has($"{locale}.slug"))
        {
            translation.Slug = input.Value($"{locale}.slug") is { } slug ? PhpInput.Text(slug) : null;
        }

        if (input.Value($"{locale}.image") is UploadedFileContent { IsValid: true } image)
        {
            if (translation.ImageFile is { } old)
            {
                replaced.Add(old);
            }

            translation.ImageFile = uploads.UploadImage(image, Folder);
        }
    }

    private Task<bool> ExistsAsync(string attribute, object? value, CancellationToken cancellationToken)
    {
        var id = PhpInput.IntVal(value);
        return attribute == "category_id"
            ? db.Categories.AnyAsync(c => c.Id == id, cancellationToken)
            : db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == id, cancellationToken); // exists:users,id reads the raw table
    }

    /// <summary><c>Product::whereIn('id', ids)-&gt;where('verification_status', '!=', 'verified')-&gt;exists()</c> (NULL never matches <c>!=</c>).</summary>
    private Task<bool> UnverifiedAsync(IReadOnlyList<long> ids, CancellationToken cancellationToken) =>
        db.Products.AnyAsync(p => ids.Contains(p.Id) && p.VerificationStatus != null && p.VerificationStatus != "verified", cancellationToken);

    private async Task<Slider?> FindAsync(string id, bool tracked, CancellationToken cancellationToken)
    {
        var key = Key(id);
        var sliders = tracked ? db.Sliders : db.Sliders.AsNoTracking();
        return await sliders.Include(s => s.Translations).FirstOrDefaultAsync(s => s.Id == key, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DashboardSliders> ViewsAsync(IReadOnlyList<DashboardSlider> items, long total, int page, CancellationToken cancellationToken)
    {
        var catalog = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);

        // provider(): belongsTo(User) — Laravel's User soft-deletes, so a deleted account prints null.
        var ids = items.Select(s => s.ProviderUserId).OfType<long>().Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var views = (await PeopleViews.LoadAsync(db, users, cancellationToken).ConfigureAwait(false)).ToDictionary(u => u.Id);
        return new DashboardSliders(items, catalog, views, total, page);
    }

    /// <summary>A route key as MySQL compares it with the id column (<c>"3abc"</c> = 3; not a number = no row).</summary>
    private static long Key(string id) => long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var key) ? key : -1;

    private void Remove(string file)
    {
        try
        {
            disk.Delete($"images/{Folder}/{file}");
        }
        catch (IOException failure)
        {
            ImageNotDeleted(logger, failure, file);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete slider image {File}")]
    private static partial void ImageNotDeleted(ILogger logger, Exception exception, string file);
}

/// <summary>
/// The <c>product_ids</c> json cast: the request value stored as JSON keeping its types (PHP arrays with <c>0..n-1</c> keys
/// as lists, others as objects; whole floats stay floats) — the API prints it back with PHP's encoder — and read back as ids.
/// </summary>
public static class SliderJson
{
    public static string Encode(object? value)
    {
        var builder = new StringBuilder();
        Write(builder, value);
        return builder.ToString();
    }

    /// <summary>The ids of a stored value: a list's or object's entries, or the scalar itself, each as MySQL casts it.</summary>
    public static IReadOnlyList<long> Ids(string? json)
    {
        if (json is null)
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var values = root.ValueKind switch
        {
            JsonValueKind.Array => root.EnumerateArray().ToList(),
            JsonValueKind.Object => root.EnumerateObject().Select(p => p.Value).ToList(),
            _ => [root],
        };
        return values.Select(v => v.ValueKind switch
        {
            JsonValueKind.Number => v.TryGetInt64(out var whole) ? whole : -1, // 1.5 matches no id
            JsonValueKind.String => PhpInput.IntVal(v.GetString()),
            JsonValueKind.True => 1L,
            _ => 0L,
        }).ToList();
    }

    private static void Write(StringBuilder b, object? value)
    {
        switch (value)
        {
            case IDictionary map:
                var keys = map.Keys.Cast<object>().ToList();
                var isList = keys.Select((k, i) => Convert.ToString(k, CultureInfo.InvariantCulture) == i.ToString(CultureInfo.InvariantCulture)).All(x => x);
                b.Append(isList ? '[' : '{');
                for (var i = 0; i < keys.Count; i++)
                {
                    b.Append(i == 0 ? "" : ",");
                    if (!isList)
                    {
                        b.Append(JsonSerializer.Serialize(Convert.ToString(keys[i], CultureInfo.InvariantCulture))).Append(':');
                    }

                    Write(b, map[keys[i]]);
                }

                b.Append(isList ? ']' : '}');
                break;
            case double real:
                var text = real.ToString("R", CultureInfo.InvariantCulture);
                b.Append(text).Append(text.Contains('.', StringComparison.Ordinal) || text.Contains('E', StringComparison.Ordinal) ? "" : ".0");
                break;
            default:
                b.Append(JsonSerializer.Serialize(value)); // null, bool, long, string
                break;
        }
    }
}
