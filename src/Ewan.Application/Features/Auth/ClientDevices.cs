using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Auth;

/// <summary>
/// <c>$user-&gt;devices()-&gt;firstOrCreate($request-&gt;only(['device_token', 'type']))</c> on a schema where a device token
/// is unique: the token's row is (re)assigned to this user (S-026 decision 2). No token sent = nothing to record (the
/// callers' rules require a token whenever Laravel's <c>firstOrCreate([])</c> would create a row).
/// </summary>
public static class ClientDevices
{
    public static async Task FirstOrCreateAsync(IAppDb db, long userId, IValidationData input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(input);
        if (input.Value("device_token") is not { } sent)
        {
            return;
        }

        var token = PhpInput.Text(sent);
        var type = input.Value("type") is { } given ? PhpInput.Text(given) : null;
        var device = await db.Devices.FirstOrDefaultAsync(d => d.DeviceToken == token, cancellationToken).ConfigureAwait(false);
        if (device is null)
        {
            db.Devices.Add(new Device { UserId = userId, DeviceToken = token, Type = type ?? "" });
            return;
        }

        device.UserId = userId;
        device.Type = type ?? device.Type;
    }
}
