using Ewan.Application.SideEffects;
using Ewan.ContractTests.Replay;
using Ewan.Domain.Model;
using Ewan.Golden;
using Ewan.Golden.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.ContractTests.SideEffects;

/// <summary>
/// Spec S-012 (carried from S-003 SC-003): the .NET push and SMS services, captured by the replay harness, produce
/// exactly the side effects recorded from Laravel — S-026 forgot_password (OurSMS) and S-052 dashboard notifications
/// (FCM to the users' Android and iOS devices; R-04: the recorded users' devices arranged on the new schema).
/// </summary>
[Trait("Category", "S012")]
[Collection(ReplayGroup.Name)]
public sealed class SideEffectParityTests(DotNetTarget target) : IClassFixture<DotNetTarget>
{
    [Fact]
    public async Task Push_matches_laravels_recorded_fcm_calls()
    {
        var ct = TestContext.Current.CancellationToken;
        await target.ResetAsync("minimal", ct);
        await target.DrainSideEffectsAsync(ct);
        long[] ids;
        await using (var db = target.CreateContext())
        {
            var client = new User { FullName = "Ahmed Client", PhoneCode = "966", Phone = "500000003" };
            var store = new User { AccountType = AccountTypes.Provider, FullName = "Store One", PhoneCode = "966", Phone = "500000004" };
            var silent = new User { FullName = "No Devices", PhoneCode = "966", Phone = "500000005" };
            db.Users.AddRange(client, store, silent);
            await db.SaveChangesAsync(ct);
            db.Devices.AddRange(
                new Device { UserId = client.Id, DeviceToken = "fcm-token-ahmed-android", Type = "android" },
                new Device { UserId = store.Id, DeviceToken = "fcm-token-store-one-ios", Type = "ios" });
            await db.SaveChangesAsync(ct);
            ids = [client.Id, store.Id, silent.Id];
        }

        await using var scope = target.Services.CreateAsyncScope();

        var sent = await scope.ServiceProvider.GetRequiredService<IPushNotifier>().PushAsync("Weekend offer", "Free delivery this weekend", ids.Select(id => (ulong)id).ToList(), null, ct);

        sent.Should().Be(2);
        Canonical(await target.DrainSideEffectsAsync(ct)).Should().Be(Canonical(Recorded("S-052/dashboard-notifications/store-push-all", 1)));
    }

    [Fact]
    public async Task Sms_matches_laravels_recorded_oursms_call()
    {
        var ct = TestContext.Current.CancellationToken;
        await target.DrainSideEffectsAsync(ct);
        await using var scope = target.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<ISmsSender>().SendAsync("512350001", "كود التحقق لمشروع ايوان القصيم هو " + 1111, ct);

        result.Should().Be((true, "SMS sent successfully."));
        Canonical(await target.DrainSideEffectsAsync(ct)).Should().Be(Canonical(Recorded("S-026/client-forgot-password/forgot-sms", 1)));
    }

    [Fact]
    public async Task No_users_is_laravels_no_users()
    {
        await using var scope = target.Services.CreateAsyncScope();

        (await scope.ServiceProvider.GetRequiredService<IPushNotifier>().PushAsync("t", "b", [], null, TestContext.Current.CancellationToken)).Should().BeNull();
    }

    private static IReadOnlyList<Golden.Model.SideEffect> Recorded(string golden, int step) =>
        GoldenFiles.ReadGolden(Paths.Contract("Goldens", golden + GoldenFiles.GoldenSuffix)).Steps[step].SideEffects;

    private static string Canonical(IReadOnlyList<Golden.Model.SideEffect> effects) =>
        string.Join("\n", effects.Select(e => $"{e.Host} {e.Method} {e.Path} {(e.Body is null ? e.TextBody : CanonicalJson.Write(e.Body))}"));
}
