using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Categories;

public sealed record SizeText(string? Name, string? Tag, string? Desc);

/// <summary>A size with its categories (sizes nest SimpleCategoryResource, so the category catalog travels with them).</summary>
public sealed record SizeDetail(long Id, int Ordering, IReadOnlyDictionary<string, SizeText> Texts, IReadOnlyList<long> CategoryIds);

public sealed record ColorDetail(long Id, string? Hex, string? ImageFile, int Ordering, IReadOnlyDictionary<string, string?> Names);

public sealed record ColorPage(IReadOnlyList<ColorDetail> Items, long Total, int PerPage, int Page);

public sealed record SizePage(CategoryCatalog Catalog, IReadOnlyList<SizeDetail> Items, long Total, int PerPage, int Page);

/// <summary>Colors: index (<see cref="Page"/> set; keyword over names, latest, 15 per page) or all (latest).</summary>
public sealed record ColorList(string? Keyword, int? Page) : IRequest<ColorPage>
{
    public const int PerPage = 15;
}

public sealed record FindColor(long Id) : IRequest<ColorDetail>;

public sealed record SaveColor(long? Id, IValidationData Input, string Locale) : IRequest<ColorDetail>;

/// <summary>False when the color is still used (FK restrict, FE-6).</summary>
public sealed record DestroyColor(long Id) : IRequest<bool>;

/// <summary>Sizes: index (<see cref="Page"/> set; <c>category_id</c>, keyword, latest, 15 per page) or all (latest).</summary>
public sealed record SizeList(string? CategoryId, string? Keyword, int? Page) : IRequest<SizePage>
{
    public const int PerPage = 15;
}

public sealed record FindSize(long Id) : IRequest<SizePage>;

public sealed record SaveSize(long? Id, IValidationData Input, string Locale) : IRequest<SizePage>;

/// <summary>False when the size is still used by a product variant (FK restrict, FE-6).</summary>
public sealed record DestroySize(long Id) : IRequest<bool>;

public sealed class ColorSizeHandlers(IAppDb db, IDbErrors errors, LaravelUploads uploads, IPublicDisk disk) :
    IRequestHandler<ColorList, ColorPage>,
    IRequestHandler<FindColor, ColorDetail>,
    IRequestHandler<SaveColor, ColorDetail>,
    IRequestHandler<DestroyColor, bool>,
    IRequestHandler<SizeList, SizePage>,
    IRequestHandler<FindSize, SizePage>,
    IRequestHandler<SaveSize, SizePage>,
    IRequestHandler<DestroySize, bool>
{
    public const string ColorFolder = "colors";

    /// <summary>ColorRequest::rules().</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> ColorRules(bool update)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("hex", "nullable|string|unique"),
            new("ordering", "nullable|unique"),
            new("image", (update ? "nullable" : "required_without:hex") + "|file"),
        };
        rules.AddRange(CountryCommandHandlers.Locales.Select(l => new KeyValuePair<string, string>($"{l}.name", $"{status}|string|between:2,45|unique")));
        return rules;
    }

    /// <summary>SizeRequest::rules().</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> SizeRules(bool update)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("category_ids", $"{status}|array|min:1"),
            new("category_ids.*", "nullable|exists:categories,id|distinct"),
            new("ordering", "nullable|unique"),
        };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new($"{locale}.name", $"{status}|string|between:1,45"));
            rules.Add(new($"{locale}.desc", "nullable|string|min:3|max:10000"));
            rules.Add(new($"{locale}.tag", $"{status}|string|between:1,45"));
        }

        return rules;
    }

    public async ValueTask<ColorPage> Handle(ColorList request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.Colors.AsNoTracking().Include(c => c.Translations).AsQueryable();
        if (!string.IsNullOrEmpty(request.Keyword))
        {
            var keyword = request.Keyword;
            query = query.Where(c => c.Translations.Any(t => t.Name!.Contains(keyword)));
        }

        query = query.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        if (request.Page is { } page)
        {
            query = query.Skip((page - 1) * ColorList.PerPage).Take(ColorList.PerPage);
        }

        var items = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ColorPage(items.Select(Color).ToList(), total, ColorList.PerPage, request.Page ?? 1);
    }

    public async ValueTask<ColorDetail> Handle(FindColor request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var color = await db.Colors.AsNoTracking().Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return Color(color);
    }

    public async ValueTask<ColorDetail> Handle(SaveColor request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var self = request.Id ?? 0;
        await LaravelValidator.ValidateAsync(input, ColorRules(request.Id is not null), request.Locale, cancellationToken,
            unique: async (attribute, value, _, ct) =>
            {
                var text = PhpInput.Text(value);
                return attribute switch
                {
                    "hex" => !await db.Colors.AnyAsync(c => c.Hex == text && c.Id != self, ct).ConfigureAwait(false),
                    "ordering" => Ordering(text) is var ordering && (ordering == 0 || !await db.Colors.AnyAsync(c => c.Ordering == ordering && c.Id != self, ct).ConfigureAwait(false)),
                    _ => !await db.Colors.AnyAsync(c => c.Id != self && c.Translations.Any(t => t.Name == text), ct).ConfigureAwait(false),
                };
            }).ConfigureAwait(false);

        // Q-05 (S025-I7): validated before the row is looked up, as Laravel's FormRequest ran before the controller's find.
        Color color;
        if (request.Id is { } id)
        {
            color = await db.Colors.Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }
        else
        {
            color = new Color();
            db.Colors.Add(color);
        }

        if (input.Has("hex"))
        {
            color.Hex = input.Value("hex") as string;
        }

        if (input.Value("ordering") is { } ordering)
        {
            color.Ordering = Ordering(PhpInput.Text(ordering));
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            if (input.Value($"{locale}.name") is string name)
            {
                var translation = color.Translations.FirstOrDefault(t => t.Locale == locale);
                if (translation is null)
                {
                    color.Translations.Add(translation = new ColorTranslation { Locale = locale });
                }

                translation.Name = name;
            }
        }

        var oldImage = color.ImageFile;
        if (input.Value("image") is UploadedFileContent { IsValid: true } image)
        {
            color.ImageFile = uploads.UploadImage(image, ColorFolder);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (oldImage is not null && oldImage != color.ImageFile)
        {
            disk.Delete($"images/{ColorFolder}/{oldImage}");
        }

        return Color(color);
    }

    public async ValueTask<bool> Handle(DestroyColor request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var color = await db.Colors.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        db.Colors.Remove(color);
        if (!await DeletedAsync(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (color.ImageFile is { } file)
        {
            disk.Delete($"images/{ColorFolder}/{file}");
        }

        return true;
    }

    public async ValueTask<SizePage> Handle(SizeList request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.Sizes.AsNoTracking().Include(s => s.Translations).AsQueryable();
        if (PhpInput.Truthy(request.CategoryId))
        {
            var category = long.TryParse(request.CategoryId!.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed) ? parsed : -1;
            query = query.Where(s => db.CategorySizes.Any(cs => cs.SizeId == s.Id && cs.CategoryId == category));
        }

        if (!string.IsNullOrEmpty(request.Keyword))
        {
            var keyword = request.Keyword;
            query = query.Where(s => s.Translations.Any(t => t.Name!.Contains(keyword)));
        }

        query = query.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        if (request.Page is { } page)
        {
            query = query.Skip((page - 1) * SizeList.PerPage).Take(SizeList.PerPage);
        }

        return await PageAsync(await query.ToListAsync(cancellationToken).ConfigureAwait(false), total, request.Page ?? 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<SizePage> Handle(FindSize request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var size = await db.Sizes.AsNoTracking().Include(s => s.Translations).FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return await PageAsync([size], 1, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<SizePage> Handle(SaveSize request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var self = request.Id ?? 0;
        await LaravelValidator.ValidateAsync(input, SizeRules(request.Id is not null), request.Locale, cancellationToken,
            unique: async (_, value, _, ct) => Ordering(PhpInput.Text(value)) is var ordering
                                               && (ordering == 0 || !await db.Sizes.AnyAsync(s => s.Ordering == ordering && s.Id != self, ct).ConfigureAwait(false)),
            exists: async (_, value, _, ct) => long.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var category)
                                               && await db.Categories.AnyAsync(c => c.Id == category, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        // Q-05 (S025-I7): validated before the row is looked up, as Laravel's FormRequest ran before the controller's find.
        Size size;
        if (request.Id is { } id)
        {
            size = await db.Sizes.Include(s => s.Translations).FirstOrDefaultAsync(s => s.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }
        else
        {
            size = new Size();
            db.Sizes.Add(size);
        }

        if (input.Value("ordering") is { } ordering)
        {
            size.Ordering = Ordering(PhpInput.Text(ordering));
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var translation = size.Translations.FirstOrDefault(t => t.Locale == locale);
            if (translation is null)
            {
                size.Translations.Add(translation = new SizeTranslation { Locale = locale });
            }

            translation.Name = input.Value($"{locale}.name") as string ?? translation.Name;
            translation.Tag = input.Value($"{locale}.tag") as string ?? translation.Tag;
            if (input.Has($"{locale}.desc"))
            {
                translation.Desc = input.Value($"{locale}.desc") as string;
            }
        }

        await using (var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (input.Value("category_ids") is System.Collections.IDictionary { Count: > 0 } categories)
            {
                // store: attach; update: sync (only when category_ids is sent).
                await db.CategorySizes.Where(cs => cs.SizeId == size.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                foreach (var category in categories.Values.Cast<object?>().OfType<object>().Select(v => long.Parse(PhpInput.Text(v).Trim(), CultureInfo.InvariantCulture)).Distinct())
                {
                    db.CategorySizes.Add(new CategorySize { SizeId = size.Id, CategoryId = category });
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return await Handle(new FindSize(size.Id), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(DestroySize request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var size = await db.Sizes.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.CategorySizes.Where(cs => cs.SizeId == size.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        db.Sizes.Remove(size);
        if (!await DeletedAsync(cancellationToken).ConfigureAwait(false))
        {
            return false; // the transaction rolls back: category links stay
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<bool> DeletedAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException failure) when (errors.IsRestrictViolation(failure))
        {
            return false;
        }
    }

    private async Task<SizePage> PageAsync(IReadOnlyList<Size> sizes, long total, int page, CancellationToken cancellationToken)
    {
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var ids = sizes.Select(s => s.Id).ToList();
        var links = await db.CategorySizes.AsNoTracking().Where(cs => ids.Contains(cs.SizeId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new SizePage(catalog, sizes.Select(s => new SizeDetail(s.Id, s.Ordering,
            s.Translations.ToDictionary(t => t.Locale, t => new SizeText(t.Name, t.Tag, t.Desc), StringComparer.Ordinal),
            links.Where(l => l.SizeId == s.Id).Select(l => l.CategoryId).OrderBy(c => c).ToList())).ToList(), total, SizeList.PerPage, page);
    }

    private static ColorDetail Color(Color color) =>
        new(color.Id, color.Hex, color.ImageFile, color.Ordering, color.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal));

    /// <summary>
    /// <c>where('ordering', $value)</c>: MySQL compares a non-number as 0. A stored 0 stands for Laravel's NULL ordering, which
    /// never equals anything, so an ordering of 0 is always unique.
    /// </summary>
    private static int Ordering(string text) =>
        int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ordering) ? ordering : 0;
}
