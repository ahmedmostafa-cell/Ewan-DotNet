using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Account;

/// <summary>
/// An address as AddressResource reads it: the row, its country (client CountryResource) and city names, and the
/// coordinates as the response shows them (store/is_default answer the unrefreshed model, so a sent coordinate keeps
/// its full precision there while the column keeps FLOAT(8,4)).
/// </summary>
public sealed record AddressView(Address Address, CountryView? Country, IReadOnlyDictionary<string, string?>? CityNames, double? Lat, double? Lng);

/// <summary><c>index</c> (and the list <c>destroy</c> answers): the user's addresses, <c>latest()</c>.</summary>
public sealed record ClientAddresses(long UserId) : IRequest<IReadOnlyList<AddressView>>;

/// <summary><c>show</c>: owned or 404.</summary>
public sealed record FindClientAddress(long UserId, long Id) : IRequest<AddressView>;

/// <summary><c>store</c> (<see cref="Id"/> null) / <c>update</c>: null = Laravel's 422 catch.</summary>
public sealed record SaveClientAddress(long UserId, long? Id, IValidationData Input, string Locale) : IRequest<AddressView?>;

/// <summary><c>is_default</c>.</summary>
public sealed record SetDefaultClientAddress(long UserId, long Id, IValidationData Input, string Locale) : IRequest<AddressView>;

/// <summary><c>destroy</c>: hard delete, then the remaining list.</summary>
public sealed record DeleteClientAddress(long UserId, long Id) : IRequest<IReadOnlyList<AddressView>>;

/// <summary>origin/release <c>Api/Client/Address/AddressController</c> + AddressRequest / IsDefaultRequest (S-027).</summary>
public sealed class ClientAddressHandlers(IAppDb db) :
    IRequestHandler<ClientAddresses, IReadOnlyList<AddressView>>,
    IRequestHandler<FindClientAddress, AddressView>,
    IRequestHandler<SaveClientAddress, AddressView?>,
    IRequestHandler<SetDefaultClientAddress, AddressView>,
    IRequestHandler<DeleteClientAddress, IReadOnlyList<AddressView>>
{
    private static readonly string[] Fields =
        ["lat", "lng", "location_description", "is_default", "full_name", "name", "country_id", "city_id", "postal_code", "phone_code", "phone"];

    public async ValueTask<IReadOnlyList<AddressView>> Handle(ClientAddresses request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await ListAsync(request.UserId, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<AddressView> Handle(FindClientAddress request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var address = await OwnedAsync(request.UserId, request.Id, cancellationToken).ConfigureAwait(false);
        return await ViewAsync(address, null, null, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<AddressView?> Handle(SaveClientAddress request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        var input = new OverlayValidationData(request.Input, overlay);

        // PhoneNumberByCountry($this->phone_code, $this->country_id): the sent code, else the country's.
        var ruleCode = input.Value("phone_code") is { } sent ? PhpInput.Text(sent) : await ClientAuthInput.PhoneCodeAsync(db, input, cancellationToken).ConfigureAwait(false);
        var required = request.Id is null ? "required" : "nullable";
        await LaravelValidator.ValidateAsync(input,
        [
            new("lat", required + "|numeric"),
            new("lng", required + "|numeric"),
            new("location_description", "nullable|string|max:255"),
            new("is_default", required + "|in:0,1"),
            new("full_name", required + "|string|max:255"),
            new("name", "nullable|string|max:255"),
            new("country_id", required + "|exists:countries,id"),
            new("city_id", required + "|exists:cities,id"),
            new("postal_code", "nullable|string|max:30"),
            new("phone_code", required + "|exists:countries,phone_code"),
            new("phone", $"{required}|numeric|phone_number_by_country:{ruleCode}"),
            new("desc", "nullable|string|max:255"),
        ], request.Locale, cancellationToken, exists: (attribute, value, _, ct) => attribute switch
        {
            "city_id" => ClientAuthInput.CountryId(value) is { } city ? db.Cities.AnyAsync(c => c.Id == city, ct) : Task.FromResult(false),
            "phone_code" => db.Countries.AnyAsync(c => c.PhoneCode == PhpInput.Text(value), ct),
            _ => ClientAuthInput.CountryId(value) is { } country ? db.Countries.AnyAsync(c => c.Id == country, ct) : Task.FromResult(false),
        }).ConfigureAwait(false);

        var address = request.Id is { } id
            ? await OwnedAsync(request.UserId, id, cancellationToken).ConfigureAwait(false)
            : db.Addresses.Add(new Address { UserId = request.UserId }).Entity;
        await DefaultsAsync(request.UserId, input.Value("is_default"), request.Id, cancellationToken).ConfigureAwait(false);
        var (lat, lng) = Apply(address, input);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // store answers the model built from the request; update answers $address->refresh().
        return request.Id is null
            ? await ViewAsync(address, lat, lng, cancellationToken).ConfigureAwait(false)
            : await ViewAsync(address, null, null, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<AddressView> Handle(SetDefaultClientAddress request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LaravelValidator.ValidateAsync(request.Input, [new("is_default", "nullable|in:0,1")], request.Locale, cancellationToken).ConfigureAwait(false);
        var address = await OwnedAsync(request.UserId, request.Id, cancellationToken).ConfigureAwait(false);
        var isDefault = request.Input.Value("is_default");
        await DefaultsAsync(request.UserId, isDefault, address.Id, cancellationToken).ConfigureAwait(false);
        if (request.Input.Has("is_default"))
        {
            address.IsDefault = IsOne(isDefault);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ViewAsync(address, null, null, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<AddressView>> Handle(DeleteClientAddress request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        db.Addresses.Remove(await OwnedAsync(request.UserId, request.Id, cancellationToken).ConfigureAwait(false));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ListAsync(request.UserId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>$address-&gt;fill($request-&gt;validated())</c>: the sent fields only; returns the coordinates as sent.</summary>
    private static (double? Lat, double? Lng) Apply(Address address, OverlayValidationData input)
    {
        double? lat = null, lng = null;
        foreach (var field in Fields.Where(input.Has))
        {
            var value = input.Value(field);
            var text = value is null ? null : PhpInput.Text(value);
            switch (field)
            {
                case "lat":
                    lat = Number(text);
                    address.Lat = Column(lat);
                    break;
                case "lng":
                    lng = Number(text);
                    address.Lng = Column(lng);
                    break;
                case "location_description": address.LocationDescription = text; break;
                case "is_default": address.IsDefault = IsOne(value); break;
                case "full_name": address.FullName = text; break;
                case "name": address.Name = text; break;
                case "country_id": address.CountryId = ClientAuthInput.CountryId(value); break;
                case "city_id": address.CityId = ClientAuthInput.CountryId(value); break;
                case "postal_code": address.PostalCode = text; break;
                case "phone_code": address.PhoneCode = text; break;
                default: address.Phone = text; break;
            }
        }

        return (lat, lng);
    }

    /// <summary><c>checkAddresses</c>: <c>$is_default == 1</c> clears the user's other default addresses.</summary>
    private async Task DefaultsAsync(long userId, object? isDefault, long? keep, CancellationToken cancellationToken)
    {
        if (IsOne(isDefault))
        {
            await db.Addresses.Where(a => a.UserId == userId && a.IsDefault && a.Id != keep)
                .ExecuteUpdateAsync(a => a.SetProperty(x => x.IsDefault, false), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// PHP <c>$value == 1</c> for the values <c>in:0,1</c> admits; a sent null reaches the NOT NULL column as 0 (Laravel's
    /// connection is not strict — recorded: 200 with <c>is_default: false</c>).
    /// </summary>
    private static bool IsOne(object? value) => value is not null && PhpInput.Text(value) == "1";

    private static double? Number(string? text) => text is null ? null : double.Parse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>FLOAT(8,4) keeps four decimals.</summary>
    private static decimal? Column(double? value) => value is { } v ? Math.Round((decimal)v, 4) : null;

    private async Task<Address> OwnedAsync(long userId, long id, CancellationToken cancellationToken) =>
        await db.Addresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId, cancellationToken).ConfigureAwait(false)
        ?? throw new ModelNotFoundException();

    private async Task<IReadOnlyList<AddressView>> ListAsync(long userId, CancellationToken cancellationToken)
    {
        var addresses = await db.Addresses.AsNoTracking().Where(a => a.UserId == userId).OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var views = new List<AddressView>(addresses.Count);
        foreach (var address in addresses)
        {
            views.Add(await ViewAsync(address, null, null, cancellationToken).ConfigureAwait(false));
        }

        return views;
    }

    private Task<AddressView> ViewAsync(Address address, double? lat, double? lng, CancellationToken cancellationToken) =>
        LoadViewAsync(db, address, lat, lng, cancellationToken);

    /// <summary>An address with its country and city names (AddressResource); shared with the order resources (S-043).</summary>
    internal static async Task<AddressView> LoadViewAsync(IAppDb db, Address address, double? lat, double? lng, CancellationToken cancellationToken)
    {
        var country = await db.Countries.AsNoTracking().Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == address.CountryId, cancellationToken).ConfigureAwait(false);
        var city = await db.Cities.AsNoTracking().Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == address.CityId, cancellationToken).ConfigureAwait(false);
        return new AddressView(
            address,
            country is null ? null : CountryView.From(country),
            city?.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal),
            lat ?? (double?)address.Lat,
            lng ?? (double?)address.Lng);
    }
}
