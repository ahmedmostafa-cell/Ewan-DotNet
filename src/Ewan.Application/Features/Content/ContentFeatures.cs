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
using Microsoft.Extensions.Logging;

namespace Ewan.Application.Features.Content;

/// <summary>
/// One of Laravel's three content models (S-019): the <c>content_blocks.type</c>, the upload folder, and whether
/// <c>{locale}.desc</c> is required (only About's request requires it).
/// </summary>
public sealed record ContentKind(string Type, string Folder, bool DescRequired)
{
    public static readonly ContentKind About = new("about", "abouts", DescRequired: true);
    public static readonly ContentKind Terms = new("terms", "terms", DescRequired: false);
    public static readonly ContentKind Privacy = new("privacy", "privacies", DescRequired: false);
}

/// <summary>One locale's translated fields and image of a block.</summary>
public sealed record ContentText(string? Title, string? Desc, string? Slug, string? ImageFile);

/// <summary>A content block as the about/term/privacy resources read it.</summary>
public sealed record ContentView(long Id, int Ordering, DateTime CreatedAtUtc, IReadOnlyDictionary<string, ContentText> Texts)
{
    public ContentText Text(string locale) => Texts.GetValueOrDefault(locale) ?? new ContentText(null, null, null, null);

    internal static ContentView From(ContentBlock block) => new(block.Id, block.Ordering, block.CreatedAt,
        block.Translations.ToDictionary(t => t.Locale, t => new ContentText(t.Title, t.Desc, t.Slug, t.ImageFile), StringComparer.Ordinal));
}

/// <summary>One page of blocks (<c>latest()-&gt;paginate()</c>, 15).</summary>
public sealed record ContentPage(IReadOnlyList<ContentView> Items, long Total, int PerPage, int Page);

public sealed record ContentPageQuery(ContentKind Kind, int Page) : IRequest<ContentPage>
{
    public const int PerPage = 15;
}

/// <summary><c>findOrFail($id)</c> within the kind (ids are shared across kinds in the new schema).</summary>
public sealed record FindContent(ContentKind Kind, long Id) : IRequest<ContentView>;

/// <summary>
/// Store (<see cref="Id"/> null) / update. Null = Laravel's <c>catch (Exception)</c> answer (422): its update calls
/// <c>findOrFail</c> inside the <c>try</c>, so a missing id is a 422 failure body, not a 404.
/// </summary>
public sealed record SaveContent(ContentKind Kind, long? Id, IValidationData Input, string Locale) : IRequest<ContentView?>;

public sealed record DestroyContent(ContentKind Kind, long Id) : IRequest;

public sealed partial class ContentHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk, ILogger<ContentHandlers> logger) :
    IRequestHandler<ContentPageQuery, ContentPage>,
    IRequestHandler<FindContent, ContentView>,
    IRequestHandler<SaveContent, ContentView?>,
    IRequestHandler<DestroyContent>
{
    /// <summary>About/Term/PrivacyRequest::rules() (<c>$status</c> = required on store, nullable on update).</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(ContentKind kind, bool update)
    {
        ArgumentNullException.ThrowIfNull(kind);
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>> { new("ordering", "nullable|numeric|unique") };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new($"{locale}.title", $"{status}|string"));
            rules.Add(new($"{locale}.desc", (kind.DescRequired ? status : "nullable") + "|string"));
            rules.Add(new($"{locale}.slug", "nullable|string"));
            rules.Add(new($"{locale}.image", "nullable|file"));
        }

        return rules;
    }

    public async ValueTask<ContentPage> Handle(ContentPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = Blocks(request.Kind);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id)
            .Skip((request.Page - 1) * ContentPageQuery.PerPage).Take(ContentPageQuery.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ContentPage(items.Select(x => ContentView.From(x)).ToList(), total, ContentPageQuery.PerPage, request.Page);
    }

    public async ValueTask<ContentView> Handle(FindContent request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var block = await Blocks(request.Kind).FirstOrDefaultAsync(b => b.Id == request.Id, cancellationToken).ConfigureAwait(false);
        return block is null ? throw new ModelNotFoundException() : ContentView.From(block);
    }

    public async ValueTask<ContentView?> Handle(SaveContent request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var kind = request.Kind;
        var input = request.Input;
        await LaravelValidator.ValidateAsync(input, Rules(kind, request.Id is not null), request.Locale, cancellationToken,
            unique: async (_, value, _, ct) => !int.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ordering)
                                               || !await db.ContentBlocks.AnyAsync(b => b.Type == kind.Type && b.Ordering == ordering && b.Id != request.Id, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        ContentBlock block;
        if (request.Id is { } id)
        {
            var found = await db.ContentBlocks.Include(b => b.Translations).FirstOrDefaultAsync(b => b.Id == id && b.Type == kind.Type, cancellationToken).ConfigureAwait(false);
            if (found is null)
            {
                return null;
            }

            block = found;
        }
        else
        {
            block = new ContentBlock { Type = kind.Type };
            db.ContentBlocks.Add(block);
        }

        if (input.Value("ordering") is { } ordering)
        {
            block.Ordering = (int)PhpInput.Number(ordering);
        }

        var replaced = new List<string>();
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var translation = block.Translations.FirstOrDefault(t => t.Locale == locale);
            if (translation is null)
            {
                translation = new ContentBlockTranslation { Locale = locale };
                block.Translations.Add(translation);
            }

            translation.Title = input.Value($"{locale}.title") as string ?? translation.Title; // required: null keeps it
            if (input.Has($"{locale}.desc"))
            {
                translation.Desc = input.Value($"{locale}.desc") as string;
            }

            if (input.Has($"{locale}.slug"))
            {
                translation.Slug = input.Value($"{locale}.slug") as string;
            }

            if (input.Value($"{locale}.image") is UploadedFileContent { IsValid: true } image)
            {
                if (translation.ImageFile is { } old)
                {
                    replaced.Add(old);
                }

                translation.ImageFile = uploads.UploadImage(image, kind.Folder);
            }
        }

        // Files are stored first and old ones removed only after the save (a failed save leaves an orphan file, never a
        // row pointing at a missing one — S-016 FR-007b).
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        replaced.ForEach(file => Remove(kind, file));
        return ContentView.From(block);
    }

    public async ValueTask<Unit> Handle(DestroyContent request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var block = await db.ContentBlocks.Include(b => b.Translations).FirstOrDefaultAsync(b => b.Id == request.Id && b.Type == request.Kind.Type, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var files = block.Translations.Select(t => t.ImageFile).OfType<string>().ToList();
        db.ContentBlocks.Remove(block);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        files.ForEach(file => Remove(request.Kind, file));
        return Unit.Value;
    }

    private IQueryable<ContentBlock> Blocks(ContentKind kind) =>
        db.ContentBlocks.AsNoTracking().Include(b => b.Translations).Where(b => b.Type == kind.Type);

    private void Remove(ContentKind kind, string file)
    {
        try
        {
            disk.Delete($"images/{kind.Folder}/{file}");
        }
        catch (IOException failure)
        {
            ImageNotDeleted(logger, failure, file);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete content image {File}")]
    private static partial void ImageNotDeleted(ILogger logger, Exception exception, string file);
}
