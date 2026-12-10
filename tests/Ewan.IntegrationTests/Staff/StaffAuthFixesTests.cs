using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Staff;

/// <summary>
/// Q-05: one fact per closed row — the Laravel-era bug answered, and the legitimate path still served.
/// </summary>
[Trait("Category", "Q05")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class StaffAuthFixesTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 900;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Next() => Interlocked.Increment(ref _sequence).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<string> SuperAdminAsync()
    {
        var (status, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["token"]!.GetValue<string>();
    }

    private async Task<User> AccountAsync(string type, Action<User>? arrange = null)
    {
        var n = Next();
        await using var db = api.CreateContext();
        var user = new User
        {
            AccountType = type,
            FullName = "Q05 " + n,
            Email = "q05" + n + "@ewan.test",
            PhoneCode = "966",
            Phone = "517" + n,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = (await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct)).Id,
            Gender = "male",
        };
        arrange?.Invoke(user);
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user;
    }

    private async Task<string> ClientTokenAsync(User client)
    {
        var (status, body) = await api.PostAsync("/api/client/login", new JsonObject
        {
            ["phone"] = client.Phone,
            ["password"] = Password,
            ["country_id"] = client.CountryId,
            ["device_token"] = "q05",
            ["type"] = "android",
        });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["token"]!.GetValue<string>();
    }

    private static string[] ErrorKeys(JsonNode body) => body["errors"]?.AsObject().Select(e => e.Key).ToArray() ?? [];

    [Fact]
    public async Task F305_a_client_token_is_signed_out_of_the_dashboard_and_may_still_log_out()
    {
        var token = await ClientTokenAsync(await AccountAsync(AccountTypes.Client));

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/profile", token: token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.Unauthorized, "Please log in first"), "Laravel showed the 403 page, and the dashboard never signed out");
        (await api.PostAsync("/api/dashboard/logout", token: token)).Status.Should().Be(HttpStatusCode.OK, "logout takes any valid token");
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: token)).Status.Should().Be(HttpStatusCode.Unauthorized, "the token is revoked");

        // Legitimate: staff without the permission still get the 403 page; staff with it get through.
        var super = await SuperAdminAsync();
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/role", token: super)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task F310_the_profile_email_must_be_an_email()
    {
        var super = await SuperAdminAsync();
        JsonObject Body(string email) => new() { ["full_name"] = "Super Admin", ["phone"] = "x", ["email"] = email, ["gender"] = "male" };

        var (bad, badBody) = await api.PostAsync("/api/dashboard/update_profile", Body("not-an-email"), super);
        (bad, ErrorKeys(badBody).Contains("email")).Should().Be((HttpStatusCode.UnprocessableEntity, true), "Laravel stored any text");
        var (_, goodBody) = await api.PostAsync("/api/dashboard/update_profile", Body("someone" + Next() + "@ewan.test"), super);
        ErrorKeys(goodBody).Should().NotContain("email", "a real address passes (phone is refused here so nothing is saved)");
    }

    [Fact]
    public async Task F407_settings_validate_their_six_unchecked_keys()
    {
        var super = await SuperAdminAsync();
        string[] keys = ["vat_percentage", "shipping_on", "shipping_price", "email", "ios_link", "android_link"];

        var (bad, badBody) = await api.PostAsync("/api/dashboard/settings", new JsonObject
        {
            ["vat_percentage"] = "150",
            ["shipping_on"] = "moon",
            ["shipping_price"] = "-5",
            ["email"] = "nope",
            ["ios_link"] = "not a url",
            ["android_link"] = "also not",
        }, super);
        bad.Should().Be(HttpStatusCode.UnprocessableEntity);
        ErrorKeys(badBody).Should().Contain(keys);

        var (_, goodBody) = await api.PostAsync("/api/dashboard/settings", new JsonObject
        {
            ["vat_percentage"] = "15",
            ["shipping_on"] = "city",
            ["shipping_price"] = "20",
            ["email"] = "info@ewan.test",
            ["ios_link"] = "https://apps.apple.com/app/ewan",
            ["android_link"] = "https://play.google.com/store/apps/details?id=ewan",
        }, super);
        ErrorKeys(goodBody).Should().NotContain(keys);
    }

    [Fact]
    public async Task S025_I7_an_update_is_validated_before_the_row_is_looked_up()
    {
        var super = await SuperAdminAsync();
        var (invalid, body) = await api.SendAsync(HttpMethod.Put, "/api/dashboard/districts/999999999", new JsonObject { ["city_id"] = 999999999 }, super);
        (invalid, ErrorKeys(body).Contains("city_id")).Should().Be((HttpStatusCode.UnprocessableEntity, true), "Laravel's FormRequest validated first");
        (await api.SendAsync(HttpMethod.Put, "/api/dashboard/districts/999999999", new JsonObject(), super)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task E7_expired_and_legacy_tokens_are_refused_while_a_fresh_login_works()
    {
        var client = await AccountAsync(AccountTypes.Client);
        var now = DateTimeOffset.UtcNow;
        var expired = LaravelJwt.Encode(LaravelJwt.UserClaims("http://ewan.test/api/client/login", (ulong)client.Id, now.AddDays(-2), LaravelJwt.NewJti(), TimeSpan.FromDays(1)), ClientAuthFixture.Secret);
        var legacyOld = LaravelJwt.Encode(LaravelJwt.UserClaims("http://ewan.test/api/client/login", (ulong)client.Id, now.AddDays(-31), LaravelJwt.NewJti()), ClientAuthFixture.Secret);
        var legacyFresh = LaravelJwt.Encode(LaravelJwt.UserClaims("http://ewan.test/api/client/login", (ulong)client.Id, now.AddDays(-1), LaravelJwt.NewJti()), ClientAuthFixture.Secret);

        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: expired)).Status.Should().Be(HttpStatusCode.Unauthorized, "Laravel's tokens never expired");
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: legacyOld)).Status.Should().Be(HttpStatusCode.Unauthorized, "a Laravel-era token past the lifetime");
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: legacyFresh)).Status.Should().Be(HttpStatusCode.OK, "a Laravel-era token within the lifetime still works");
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: await ClientTokenAsync(client))).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Q02_N1_a_client_token_is_refused_by_every_store_route_but_may_log_out()
    {
        var token = await ClientTokenAsync(await AccountAsync(AccountTypes.Client));

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/profile", token: token);
        (status, body["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.Unauthorized, "These sign-in details are not for a store account"));
        (await api.SendAsync(HttpMethod.Get, "/api/v2/provider/own_products", token: token)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/own_products", token: token, locale: "ar")).Body["message"]!.GetValue<string>().Should().Be("بيانات تسجيل الدخول غير صحيحة");
        (await api.PostAsync("/api/provider/logout", new JsonObject { ["device_token"] = "q05" }, token)).Status.Should().NotBe(HttpStatusCode.Unauthorized, "logout is exempt");
    }

    [Fact]
    public async Task E5_a_new_phone_gets_its_stored_code_by_sms_when_the_service_is_on()
    {
        var client = await AccountAsync(AccountTypes.Client);
        var token = await ClientTokenAsync(client);
        var phone = "58" + Next() + "3";
        await api.SettingAsync("use_sms_service", "enable");
        try
        {
            var (status, body) = await api.PostAsync("/api/client/add_phone", new JsonObject { ["phone"] = phone, ["phone_code"] = "966" }, token);

            status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
            await using var db = api.CreateContext();
            var code = await db.PhoneChangeRequests.Where(r => r.UserId == client.Id).Select(r => r.Code).SingleAsync(Ct);
            api.Sms.Sent.Should().Contain(s => s.Mobile == phone && s.Message.EndsWith(code!, StringComparison.Ordinal), "Laravel stored 1111 and texted nothing");
        }
        finally
        {
            await api.SettingAsync("use_sms_service", null);
        }
    }

    [Fact]
    public async Task E5_codes_are_random_and_never_shown_when_exposure_is_off()
    {
        await using var hidden = api.Factory.WithWebHostBuilder(b => b.UseSetting("Otp:ExposeCodes", "false").UseSetting("Otp:FixedCode", ""));
        var unverified = await AccountAsync(AccountTypes.Client, u => (u.IsActive, u.PhoneVerifiedAt, u.VerifiedCode) = (false, null, "1234"));

        using var client = hidden.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/client/login");
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(new JsonObject
        {
            ["phone"] = unverified.Phone,
            ["password"] = Password,
            ["country_id"] = unverified.CountryId,
            ["device_token"] = "q05",
            ["type"] = "android",
        }.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, Ct);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!;

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        body.AsObject().ContainsKey("dev_message").Should().BeTrue("the field stays for the apps");
        body["dev_message"].Should().BeNull("Laravel answered every code in the response");
        await using var db = api.CreateContext();
        var stored = await db.Users.Where(u => u.Id == unverified.Id).Select(u => u.VerifiedCode).SingleAsync(Ct);
        long.Parse(stored!, CultureInfo.InvariantCulture).Should().BeInRange(1111, 9999).And.NotBe(1234, "a new code is stored");

        // Legitimate: development keeps the shown fixed code the apps' testers use.
        var (_, dev) = await api.PostAsync("/api/client/login", new JsonObject
        {
            ["phone"] = unverified.Phone,
            ["password"] = Password,
            ["country_id"] = unverified.CountryId,
            ["device_token"] = "q05",
            ["type"] = "android",
        });
        dev["dev_message"]!.GetValue<long>().Should().Be(1111);
    }
}
