using System.Collections;
using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;

namespace Ewan.Application.Features.Countries;

/// <summary>
/// Dashboard <c>store</c> (<see cref="Id"/> null) and <c>update</c>: CountryRequest validation, translations, area,
/// image, and on update the phone-code cascade (S-016 FR-005…FR-007b). Null result = the cascade broke account
/// uniqueness and everything was rolled back (CountryRequest's <c>dashboard/api.update.fail</c> body).
/// </summary>
public sealed record SaveCountry(long? Id, IValidationData Input, string Locale) : IRequest<CountryView?>;

/// <summary>Dashboard <c>destroy</c>: false when the country is still in use (FK restrict, FE-3).</summary>
public sealed record DestroyCountry(long Id) : IRequest<bool>;

public sealed partial class CountryCommandHandlers(IAppDb db, IDbErrors errors, LaravelUploads uploads, IPublicDisk disk, ILogger<CountryCommandHandlers> logger) :
    IRequestHandler<SaveCountry, CountryView?>,
    IRequestHandler<DestroyCountry, bool>
{
    public const string ImageFolder = "country";
    public static readonly string[] Locales = ["ar", "en"];
    public const string Continents = "africa,europe,asia,south_america,north_america,australia";

    private static readonly string[] TextFields = ["name", "nationality", "currency", "slug"];
    private static readonly GeometryFactory Geometry = new();

    /// <summary>CountryRequest::rules() in declaration order (<c>$status</c> = required on store, nullable on update).</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("phone_code", $"{status}|numeric|digits_between:1,3|unique"),
            new("short_name", "nullable|string"),
            new("phone_number_limit", "nullable|numeric"),
            new("continent", $"{status}|in:{Continents}"),
            new("image", $"{status}|file"),
            new("area", "nullable|array|min:4"),
            new("area.*", "nullable|array"),
            new("area.*.lat", "nullable|numeric"),
            new("area.*.lng", "nullable|numeric"),
        };
        foreach (var locale in Locales)
        {
            rules.Add(new($"{locale}.name", $"{status}|string|between:2,45"));
            rules.Add(new($"{locale}.nationality", $"{status}|string|between:2,45"));
            rules.Add(new($"{locale}.currency", $"{status}|string|between:2,45"));
            rules.Add(new($"{locale}.slug", "nullable|string|between:2,45"));
        }

        return rules;
    }

    public async ValueTask<CountryView?> Handle(SaveCountry request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Country country;
        if (request.Id is { } id)
        {
            // CountryRequest::rules() runs findOrFail before validating: a missing id is a 404 first.
            country = await db.Countries.Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }
        else
        {
            country = new Country();
            db.Countries.Add(country);
        }

        var input = request.Input;
        await LaravelValidator.ValidateAsync(input, Rules(request.Id is not null), request.Locale, cancellationToken,
            async (_, value, _, ct) => !await db.Countries.AnyAsync(c => c.PhoneCode == Text(value) && c.Id != country.Id, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        var oldCode = country.PhoneCode;
        Apply(country, input);
        var oldImage = country.ImageFile;
        var newImage = input.Value("image") is UploadedFileContent { IsValid: true } file ? uploads.UploadImage(file, ImageFolder) : null;
        country.ImageFile = newImage ?? oldImage;

        try
        {
            await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var newCode = Text(input.Value("phone_code"));
            if (request.Id is not null && PhpTruthy(newCode) && newCode != oldCode)
            {
                await db.Users.IgnoreQueryFilters().Where(u => u.PhoneCode == oldCode)
                    .ExecuteUpdateAsync(u => u.SetProperty(x => x.PhoneCode, newCode), cancellationToken).ConfigureAwait(false);
                await db.Providers.Where(p => p.PhoneCode == oldCode)
                    .ExecuteUpdateAsync(p => p.SetProperty(x => x.PhoneCode, newCode), cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            Remove(newImage);
            if (errors.IsUniqueViolation(failure))
            {
                return null;
            }

            throw;
        }

        if (newImage is not null)
        {
            Remove(oldImage);
        }

        return CountryView.From(country);
    }

    public async ValueTask<bool> Handle(DestroyCountry request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var country = await db.Countries.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        db.Countries.Remove(country);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException failure) when (errors.IsRestrictViolation(failure))
        {
            return false;
        }

        Remove(country.ImageFile);
        return true;
    }

    /// <summary><c>$request-&gt;safe()-&gt;except(['image'])</c> applied to the model (S-016 FR-006, FR-007a).</summary>
    private static void Apply(Country country, IValidationData input)
    {
        if (input.Has("phone_code") && input.Value("phone_code") is { } code)
        {
            country.PhoneCode = Text(code);
        }

        if (input.Has("short_name"))
        {
            country.ShortName = input.Value("short_name") as string;
        }

        if (input.Has("phone_number_limit"))
        {
            country.PhoneNumberLimit = input.Value("phone_number_limit") is { } limit
                ? (int)Math.Round(double.Parse(Text(limit).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture), MidpointRounding.AwayFromZero)
                : null;
        }

        if (input.Has("continent") && input.Value("continent") is string continent)
        {
            country.Continent = continent;
        }

        if (input.Has("area"))
        {
            country.Area = input.Value("area") is IDictionary points ? Polygon(points) : null;
        }

        foreach (var locale in Locales)
        {
            var translation = country.Translations.FirstOrDefault(t => t.Locale == locale);
            foreach (var field in TextFields.Where(f => input.Has($"{locale}.{f}")))
            {
                var value = input.Value($"{locale}.{field}") as string;
                if (value is null && field != "slug")
                {
                    continue; // non-nullable in the new schema: an explicit null keeps the stored value (FE-3)
                }

                if (translation is null)
                {
                    translation = new CountryTranslation { Locale = locale };
                    country.Translations.Add(translation);
                }

                _ = field switch
                {
                    "name" => translation.Name = value,
                    "nationality" => translation.Nationality = value,
                    "currency" => translation.Currency = value,
                    _ => translation.Slug = value,
                };
            }
        }
    }

    /// <summary>Country::setAreaAttribute: Point(lat, lng) per entry, closed with the first point.</summary>
    private static Polygon Polygon(IDictionary points)
    {
        var coordinates = points.Values.Cast<object?>().Select(p => p is IDictionary point
            ? new Coordinate(Number(point["lng"]), Number(point["lat"]))
            : new Coordinate(0, 0)).ToList();
        coordinates.Add(coordinates[0].Copy());
        return Geometry.CreatePolygon(coordinates.ToArray());
    }

    private static double Number(object? value) =>
        value is null ? 0 : double.Parse(Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);

    private void Remove(string? file)
    {
        if (file is null)
        {
            return;
        }

        try
        {
            disk.Delete($"images/{ImageFolder}/{file}");
        }
        catch (IOException failure)
        {
            // After commit a failed delete leaves an orphan file, never a row pointing at a missing file (FR-007b).
            ImageNotDeleted(logger, failure, file);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete country image {File}")]
    private static partial void ImageNotDeleted(ILogger logger, Exception exception, string file);

    private static bool PhpTruthy(string value) => value.Length > 0 && value != "0";

    private static string Text(object? value) => value switch
    {
        null => "",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };
}
