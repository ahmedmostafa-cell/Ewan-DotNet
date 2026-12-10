using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Settings;

public sealed record SettingView(long Id, string Key, string? Value);

/// <summary>One page of settings (<c>latest()-&gt;paginate(25)</c>).</summary>
public sealed record SettingPage(IReadOnlyList<SettingView> Items, long Total, int PerPage, int Page);

public sealed record SettingPageQuery(int Page) : IRequest<SettingPage>
{
    public const int PerPage = 25;
}

/// <summary>
/// Dashboard <c>store</c>: SettingRequest, then <c>updateOrCreate(['key' =&gt; trim($key)], ['value' =&gt; $value])</c> per
/// validated key in one transaction. Answers the settings that existed before the request, refreshed
/// (<c>$setting-&gt;fresh()</c> on the collection loaded first), in <c>latest()</c> order — new keys are not listed.
/// </summary>
public sealed record SaveSettings(IValidationData Input, string Locale) : IRequest<IReadOnlyList<SettingView>>;

public sealed class SettingHandlers(IAppDb db) :
    IRequestHandler<SettingPageQuery, SettingPage>,
    IRequestHandler<SaveSettings, IReadOnlyList<SettingView>>
{
    /// <summary>
    /// The store balance at or below which a store takes no orders (checkout, <c>is_pay_his_arrears</c>): a positive
    /// value is a deposit the store must keep, zero or a negative value the debt it may run (Laravel's only option, kept).
    /// ±1,000,000 bounds a typo that would stop every store at once (Q-03 decision 2).
    /// </summary>
    public const string MinProviderWalletRule = "required|numeric|between:-1000000,1000000";

    /// <summary>
    /// SettingRequest::rules() (the doubled <c>||</c> is Laravel's own text; empty rules are ignored). Q-03 (QC F406):
    /// Laravel's <c>min_provider_wallet</c> rule was <c>max:0</c>, so no positive minimum could be saved; it is now
    /// <see cref="MinProviderWalletRule"/>. Q-05 (QC F407): the settings the cart, checkout and contact page read but Laravel
    /// offered no way to edit (VAT, shipping mode and price per km, contact e-mail, store links) are editable too.
    /// </summary>
    public static readonly IReadOnlyList<KeyValuePair<string, string>> Rules =
    [
        new("app_percentage", "required|integer|min:0"),
        new("allowed_days_for_return", "required|integer|min:0"),
        new("facebook", "nullable|url"),
        new("twitter", "nullable|url"),
        new("youtube", "nullable|url"),
        new("instagram", "nullable|url"),
        new("whatsapp", "nullable||string|max:250"),
        new("pinterest", "nullable|url"),
        new("tik_tok", "nullable|url"),
        new("snapchat", "nullable|url"),
        new("phone", "nullable||string|max:250"),
        new("description_location", "nullable|string|max:250"),
        new("lat", "nullable|numeric"),
        new("lng", "nullable|numeric"),
        new("max_charge", "nullable|numeric|min:0"),
        new("min_provider_wallet", MinProviderWalletRule),
        new("return_policy_ar", "nullable|string|between:3,100000"),
        new("return_policy_en", "nullable|string|between:3,100000"),
        new("vat_percentage", "nullable|numeric|between:0,100"),
        new("shipping_on", "nullable|in:distance,city"),
        new("shipping_price", "nullable|numeric|min:0"),
        new("email", "nullable|email|max:250"),
        new("ios_link", "nullable|url"),
        new("android_link", "nullable|url"),
    ];

    public async ValueTask<SettingPage> Handle(SettingPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var total = await db.Settings.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var items = await Latest().Skip((request.Page - 1) * SettingPageQuery.PerPage).Take(SettingPageQuery.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new SettingPage(items, total, SettingPageQuery.PerPage, request.Page);
    }

    public async ValueTask<IReadOnlyList<SettingView>> Handle(SaveSettings request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var before = await Latest().Select(s => s.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(request.Input, Rules, request.Locale, cancellationToken).ConfigureAwait(false);

        await using (var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            foreach (var key in Rules.Select(r => r.Key).Where(request.Input.Has))
            {
                var value = request.Input.Value(key) is { } given ? PhpInput.Text(given) : null;
                var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken).ConfigureAwait(false);
                if (setting is null)
                {
                    db.Settings.Add(new Setting { Key = key, Value = value });
                }
                else
                {
                    setting.Value = value;
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        var fresh = await db.Settings.AsNoTracking().Where(s => before.Contains(s.Id))
            .Select(s => new SettingView(s.Id, s.Key, s.Value)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return before.Select(id => fresh.Single(s => s.Id == id)).ToList();
    }

    private IQueryable<SettingView> Latest() =>
        db.Settings.AsNoTracking().OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).Select(s => new SettingView(s.Id, s.Key, s.Value));
}
