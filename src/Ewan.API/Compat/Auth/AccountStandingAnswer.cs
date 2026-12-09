using Ewan.API.Compat.Output;
using Ewan.Application.Features.Auth;
using Ewan.Application.Localization;
using Ewan.Domain.Model;

namespace Ewan.API.Compat.Auth;

/// <summary>
/// The 403 bodies client and provider login give an inactive or banned account (Laravel's <c>AuthController@login</c>);
/// Q-02 (QC F203) gives the same answer on every authenticated app request.
/// </summary>
public static class AccountStandingAnswer
{
    public static PhpJsonResult For(AccountRefusal refusal, User user, string locale)
    {
        ArgumentNullException.ThrowIfNull(user);
        var message = refusal == AccountRefusal.Inactive
            ? LaravelTranslator.Default.Get("api.auth.account_is_not_activated", locale)
            : LaravelTranslator.Default.Get("api.auth.account_banned_by_admin", locale, new Dictionary<string, string> { ["ban_reason"] = user.BanReason ?? "" });
        return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", message), ("is_active", user.IsActive), ("is_ban", user.IsBanned)),
            StatusCodes.Status403Forbidden);
    }
}

/// <summary>Marks a route an inactive or banned account may still call (signing out).</summary>
public sealed class AllowsRefusedAccountMetadata
{
    public static readonly AllowsRefusedAccountMetadata Instance = new();

    private AllowsRefusedAccountMetadata()
    {
    }
}
