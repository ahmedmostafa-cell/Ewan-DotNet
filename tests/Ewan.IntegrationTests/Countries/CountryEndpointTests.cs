using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.API;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.Application.Features.Countries;
using Ewan.Application.Identity;
using Ewan.Application.Persistence;
using Ewan.Application.RateLimiting;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Data;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ewan.IntegrationTests.Countries;

/// <summary>The API on a seeded new schema (small, seed 42) with in-memory throttle/revocation stores and a temp disk.</summary>
public sealed class CountriesApiFixture : IAsyncLifetime
{
    public const string Secret = "countries-test-jwt-secret-0123456789abcdef";

    private readonly MySqlContainerFixture _mysql = new();

    public WebApplicationFactory<ApiAssemblyMarker> Factory { get; private set; } = null!;

    public string StorageRoot { get; } = Directory.CreateTempSubdirectory("ewan-countries-").FullName;

    public AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        AppDbContextFactory.Configure(options, _mysql.ConnectionString).AddInterceptors(new TimestampInterceptor(TimeProvider.System));
        return new AppDbContext(options.Options);
    }

    public async ValueTask InitializeAsync()
    {
        await _mysql.InitializeAsync();
        await SimulationSeeder.ResetAndSeedAsync(_mysql.ConnectionString, SeedOptions.For(SeedScale.Small, 42), TestContext.Current.CancellationToken);
        Factory = new WebApplicationFactory<ApiAssemblyMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Ewan", _mysql.ConnectionString);
            builder.UseSetting("Laravel:JwtSecret", Secret);
            builder.UseSetting("Laravel:StorageRoot", StorageRoot);
            builder.UseSetting("Laravel:FilesystemDriver", "public");
            builder.UseSetting("Laravel:AppUrl", "http://ewan.test");
            builder.ConfigureTestServices(services => services
                .AddSingleton<IRateLimitStore, NoLimits>()
                .AddSingleton<IRevocationStore, NoRevocations>());
        });
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _mysql.DisposeAsync();
        Directory.Delete(StorageRoot, recursive: true);
    }

    public async Task<string> TokenForAsync(Func<User, bool> who)
    {
        await using var db = CreateContext();
        var user = (await db.Users.ToListAsync()).First(who);
        return LaravelJwt.Encode(LaravelJwt.UserClaims("http://ewan.test", (ulong)user.Id, DateTimeOffset.UtcNow, LaravelJwt.NewJti()), Secret);
    }

    /// <summary>A JSON request as the dashboard and apps send it (host ewan.test, Accept-Language, optional bearer).</summary>
    public async Task<(HttpStatusCode Status, JsonNode Body)> SendJsonAsync(HttpMethod method, string path, string? token = null, JsonNode? json = null, string locale = "en")
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptLanguage.ParseAdd(locale);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!);
    }

    /// <summary>A multipart request (form fields + PNG uploads by field name), as the dashboard sends files.</summary>
    public async Task<(HttpStatusCode Status, JsonNode Body)> SendFormAsync(HttpMethod method, string path, string? token, IEnumerable<(string Name, string Value)> fields, params string[] pngFields)
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptLanguage.ParseAdd("en");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value, Encoding.UTF8), name);
        }

        foreach (var name in pngFields)
        {
            var file = new ByteArrayContent(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, name, "image.png");
        }

        request.Content = form;
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!);
    }

    /// <summary>The temp public disk path of a URL the API returned.</summary>
    public string StoredPath(string url) =>
        Path.Combine(StorageRoot, "public", url[(url.IndexOf("/storage/", StringComparison.Ordinal) + "/storage/".Length)..].Replace('/', Path.DirectorySeparatorChar));

    private sealed class NoLimits : IRateLimitStore
    {
        public Task<long> AttemptsAsync(string key, CancellationToken cancellationToken) => Task.FromResult(0L);

        public Task<bool> TooManyAttemptsAsync(string key, int maxAttempts, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<long> HitAsync(string key, int decaySeconds, CancellationToken cancellationToken) => Task.FromResult(1L);
    }

    private sealed class NoRevocations : IRevocationStore
    {
        public Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task RevokeAsync(string jti, DateTimeOffset? until, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>S-016 behaviour on the new schema: lists, paging, writes, cascade, image sequencing, deletes, permissions.</summary>
[Trait("Category", "S016")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class CountryEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Apps_list_countries_latest_first_in_the_request_language()
    {
        var client = await SendAsync(HttpMethod.Get, "/api/client/countries", locale: "ar");
        var provider = await SendAsync(HttpMethod.Get, "/api/provider/countries", locale: "ar");

        client.Status.Should().Be(HttpStatusCode.OK);
        provider.Body.ToJsonString().Should().Be(client.Body.ToJsonString());
        var seeded = client.Body["data"]!.AsArray().Where(c => c!["phone_code"]!.GetValue<string>() is "966" or "20").ToList();
        seeded.Select(c => c!["name"]!.GetValue<string>()).Should().Equal(["مصر", "السعودية"], "same creation time → higher id first");
        seeded[0]!["flag"]!.GetValue<string>().Should().EndWith("/dashboardAssets/images/cover/cover_sm.png");
        (await SendAsync(HttpMethod.Get, "/api/client/countries", locale: "fr")).Body["data"]!.AsArray()
            .Should().OnlyContain(c => c!["name"]!.GetValue<string>() == "", "no fallback locale");
    }

    [Fact]
    public async Task Dashboard_index_searches_and_pages()
    {
        var token = await Admin();

        var egypt = await SendAsync(HttpMethod.Get, "/api/dashboard/countries?keyword=Egy", token);
        egypt.Body["data"]!.AsArray().Select(c => c!["short_name"]!.GetValue<string>()).Should().Equal("EG");
        egypt.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(15);
        (await SendAsync(HttpMethod.Get, "/api/dashboard/countries?keyword=ر.س", token)).Body["data"]!.AsArray().Should().HaveCountGreaterThanOrEqualTo(2, "currency matches");
        (await SendAsync(HttpMethod.Get, "/api/dashboard/countries?page=abc", token)).Body["meta"]!["current_page"]!.GetValue<int>().Should().Be(1);
        (await SendAsync(HttpMethod.Get, "/api/dashboard/countries?page=2", token)).Body["data"]!.AsArray().Should().BeEmpty();
        (await SendAsync(HttpMethod.Get, "/api/dashboard/countries_without_pagination", token)).Body["data"]!.AsArray().Should().HaveCountGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Show_and_cities_use_laravels_resources_and_404s()
    {
        var token = await Admin();

        var saudi = (await SendAsync(HttpMethod.Get, "/api/dashboard/countries/1", token)).Body["data"]!;
        saudi["ar"]!["name"]!.GetValue<string>().Should().Be("السعودية");
        saudi["en"]!["nationality"]!.GetValue<string>().Should().Be("Saudi");
        saudi["area"]!.AsArray().Should().BeEmpty();
        var cities = (await SendAsync(HttpMethod.Get, "/api/dashboard/country/1/cities", token, locale: "en")).Body["data"]!.AsArray();
        cities.Select(c => c!["name"]!.GetValue<string>()).Should().Equal("Riyadh", "Jeddah", "Dammam", "Makkah");
        cities[0]!["is_shapping"]!.GetValue<bool>().Should().BeTrue();
        cities[0]!["slug"].Should().BeNull("Laravel reads a non-existent cities.slug column");
        cities[0]!["shipping_price"]!.ToJsonString().Should().Be("25");
        (await SendAsync(HttpMethod.Get, "/api/dashboard/countries/999", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, "/api/dashboard/countries/abc", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, "/api/dashboard/country/999/cities", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Store_creates_translations_area_and_image()
    {
        var created = await StoreAsync("971", "AE");

        created.Status.Should().Be(HttpStatusCode.Created, "Laravel answers 201 for a model created in the request");
        created.Body["message"]!.GetValue<string>().Should().Be("added successfully");
        var data = created.Body["data"]!;
        data["en"]!["name"]!.GetValue<string>().Should().Be("Country AE");
        data["area"]!.AsArray().Should().HaveCount(5, "closed with the first point");
        data["area"]![4]!.ToJsonString().Should().Be(data["area"]![0]!.ToJsonString());
        var image = data["image"]!.GetValue<string>();
        image.Should().Contain("/storage/images/country/");
        File.Exists(Stored(image)).Should().BeTrue();
    }

    [Fact]
    public async Task Store_validation_matches_laravels_rules()
    {
        var failure = await SendAsync(HttpMethod.Post, "/api/dashboard/countries", await Admin(), json: new JsonObject());

        failure.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        failure.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal(
            "phone_code", "continent", "image", "ar.name", "ar.nationality", "ar.currency", "en.name", "en.nationality", "en.currency");
        var taken = await SendAsync(HttpMethod.Post, "/api/dashboard/countries", await Admin(), json: new JsonObject { ["phone_code"] = "966" });
        taken.Body["errors"]!["phone_code"]![0]!.GetValue<string>().Should().EndWith("has already been taken.");
    }

    [Fact]
    public async Task Update_cascades_the_phone_code_and_handles_nulls_and_rounding()
    {
        var id = Id(await StoreAsync("975", "QA"));
        long userId, providerId;
        await using (var db = api.CreateContext())
        {
            var user = new User { FullName = "Code Holder", PhoneCode = "975", Phone = "599000001" };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            var provider = new Provider { UserId = user.Id, PhoneCode = "975", Phone = "599000001" };
            db.Providers.Add(provider);
            await db.SaveChangesAsync(Ct);
            (userId, providerId) = (user.Id, provider.Id);
        }

        var updated = await SendAsync(HttpMethod.Patch, $"/api/dashboard/countries/{id}", await Admin(), json: new JsonObject
        {
            ["phone_code"] = "976",
            ["short_name"] = null,
            ["phone_number_limit"] = "9.5",
            ["continent"] = null,
            ["en"] = new JsonObject { ["name"] = null, ["slug"] = null },
        });

        updated.Status.Should().Be(HttpStatusCode.OK);
        updated.Body["message"]!.GetValue<string>().Should().Be("update successfully");
        var data = updated.Body["data"]!;
        data["phone_code"]!.GetValue<string>().Should().Be("976");
        data["short_name"].Should().BeNull("nullable column cleared");
        data["phone_number_limit"]!.GetValue<long>().Should().Be(10, "rounded half away from zero");
        data["continent"]!.GetValue<string>().Should().Be("asia", "non-nullable: explicit null keeps it (FE-3)");
        data["en"]!["name"]!.GetValue<string>().Should().Be("Country QA");
        data["en"]!["slug"].Should().BeNull();
        await using var check = api.CreateContext();
        (await check.Users.SingleAsync(u => u.Id == userId, Ct)).PhoneCode.Should().Be("976");
        (await check.Providers.SingleAsync(p => p.Id == providerId, Ct)).PhoneCode.Should().Be("976");
    }

    [Fact]
    public async Task Nullable_columns_clear_a_falsy_phone_code_skips_the_cascade_and_odd_points_become_zero()
    {
        var id = Id(await StoreAsync("981", "BH"));
        var token = await Admin();

        var cleared = await SendAsync(HttpMethod.Patch, $"/api/dashboard/countries/{id}", token, json: new JsonObject
        {
            ["phone_number_limit"] = null,
            ["area"] = null,
            ["phone_code"] = "0",
        });
        cleared.Body["data"]!["phone_number_limit"].Should().BeNull();
        cleared.Body["data"]!["area"]!.AsArray().Should().BeEmpty();
        cleared.Body["data"]!["phone_code"]!.GetValue<string>().Should().Be("0", "\"0\" is PHP-falsy: stored, but no cascade");

        var odd = await SendAsync(HttpMethod.Patch, $"/api/dashboard/countries/{id}", token, json: new JsonObject
        {
            ["area"] = new JsonArray(null, new JsonObject { ["lng"] = 1 }, new JsonObject { ["lat"] = 2, ["lng"] = 2 }, new JsonObject { ["lat"] = 3, ["lng"] = 1 }),
        });
        odd.Body["data"]!["area"]!.ToJsonString().Should().StartWith("""[{"lat":0,"lng":0},{"lat":0,"lng":1}""");
    }

    [Fact]
    public async Task Unclassified_write_failures_propagate_and_failed_old_image_deletes_are_only_logged()
    {
        var created = await StoreAsync("982", "LB");
        var id = Id(created);
        await using (var db = api.CreateContext())
        {
            db.Users.AddRange(
                new User { FullName = "Old", PhoneCode = "982", Phone = "597000001" },
                new User { FullName = "New", PhoneCode = "983", Phone = "597000001" });
            await db.SaveChangesAsync(Ct);
        }

        using var scope = api.Factory.Services.CreateScope();
        var uploads = scope.ServiceProvider.GetRequiredService<LaravelUploads>();
        var disk = scope.ServiceProvider.GetRequiredService<IPublicDisk>();
        var folder = Path.Combine(api.StorageRoot, "public", "images", "country");
        var before = Directory.GetFiles(folder).Length;

        await using (var db = api.CreateContext())
        {
            var blind = new CountryCommandHandlers(db, new NoClassification(), uploads, disk, new ListLogger(enabled: true));
            await FluentActions.Awaiting(async () => await blind.Handle(Save(id, ("phone_code", "983")), Ct))
                .Should().ThrowAsync<Exception>("only a classified unique violation becomes the 422 body");
        }

        Directory.GetFiles(folder).Length.Should().Be(before, "the new upload is still removed");

        foreach (var enabled in new[] { true, false })
        {
            var logger = new ListLogger(enabled);
            var oldImage = await ImageOfAsync(id);
            await using var db = api.CreateContext();
            var handler = new CountryCommandHandlers(db, new NoClassification(), uploads, new UndeletableDisk(disk), logger);

            var saved = await handler.Handle(Save(id), Ct);

            saved!.ImageFile.Should().NotBe(oldImage);
            File.Exists(Path.Combine(folder, oldImage)).Should().BeTrue("the failed delete leaves an orphan file only");
            logger.Warnings.Should().Be(enabled ? 1 : 0);
        }
    }

    private async Task<string> ImageOfAsync(long id)
    {
        await using var db = api.CreateContext();
        return (await db.Countries.SingleAsync(c => c.Id == id, Ct)).ImageFile!;
    }

    private static SaveCountry Save(long id, params (string Name, string Value)[] fields)
    {
        var png = new UploadedFileContent("flag.png", "image/png", Convert.FromBase64String(Png));
        var input = new LaravelInput(PhpFormParser.Parse(fields.Select(f => KeyValuePair.Create(f.Name, f.Value))), files: Php.Obj(("image", png)));
        return new SaveCountry(id, new LaravelValidationData(input), "en");
    }

    [Fact]
    public async Task A_cascade_that_breaks_account_uniqueness_rolls_back_and_keeps_files()
    {
        var created = await StoreAsync("977", "YE");
        var id = Id(created);
        var oldImage = Stored(created.Body["data"]!["image"]!.GetValue<string>());
        await using (var db = api.CreateContext())
        {
            db.Users.AddRange(
                new User { FullName = "Old Code", PhoneCode = "977", Phone = "598000001" },
                new User { FullName = "New Code", PhoneCode = "978", Phone = "598000001" });
            await db.SaveChangesAsync(Ct);
        }

        var before = Directory.GetFiles(Path.GetDirectoryName(oldImage)!).Length;
        var refused = await SendAsync(HttpMethod.Post, $"/api/dashboard/countries/{id}", await Admin(), form: Form(("_method", "PUT"), ("phone_code", "978")), image: true);

        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        refused.Body.ToJsonString().Should().Be("""{"status":"fail","data":null,"message":"The update failed: the change would clash with existing data"}""");
        Directory.GetFiles(Path.GetDirectoryName(oldImage)!).Length.Should().Be(before, "the new upload is deleted on rollback");
        File.Exists(oldImage).Should().BeTrue();
        await using var check = api.CreateContext();
        (await check.Countries.SingleAsync(c => c.Id == id, Ct)).PhoneCode.Should().Be("977");
    }

    [Fact]
    public async Task A_new_image_replaces_the_old_one_after_commit()
    {
        var created = await StoreAsync("979", "OM");
        var oldImage = Stored(created.Body["data"]!["image"]!.GetValue<string>());

        var updated = await SendAsync(HttpMethod.Post, $"/api/dashboard/countries/{Id(created)}", await Admin(), form: Form(("_method", "PATCH")), image: true);

        var newImage = Stored(updated.Body["data"]!["image"]!.GetValue<string>());
        File.Exists(newImage).Should().BeTrue();
        File.Exists(oldImage).Should().Be(newImage == oldImage, "the old file is removed unless the re-encoded upload has the same name");
    }

    [Fact]
    public async Task Destroy_removes_unused_countries_and_refuses_used_ones()
    {
        var token = await Admin();
        var created = await StoreAsync("980", "KW");
        var image = Stored(created.Body["data"]!["image"]!.GetValue<string>());

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/dashboard/countries/{Id(created)}", token);
        deleted.Body.ToJsonString().Should().Be("""{"status":"success","data":null,"messages":"deleted successfully"}""");
        File.Exists(image).Should().BeFalse();

        var refused = await SendAsync(HttpMethod.Delete, "/api/dashboard/countries/1", token);
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        refused.Body["status"]!.GetValue<string>().Should().Be("fail");
        refused.Body["data"].Should().BeNull();
        refused.Body["messages"]!.GetValue<string>().Should().Be(Ewan.Application.Localization.LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", "en"));
        (await SendAsync(HttpMethod.Delete, "/api/dashboard/countries/999", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("GET", "/api/dashboard/countries")]
    [InlineData("POST", "/api/dashboard/countries")]
    [InlineData("GET", "/api/dashboard/countries_without_pagination")]
    [InlineData("GET", "/api/dashboard/countries/1")]
    [InlineData("PUT", "/api/dashboard/countries/1")]
    [InlineData("PATCH", "/api/dashboard/countries/1")]
    [InlineData("DELETE", "/api/dashboard/countries/1")]
    [InlineData("GET", "/api/dashboard/country/1/cities")]
    public async Task Dashboard_routes_need_staff_with_the_countries_permission(string method, string path)
    {
        (await SendAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private async Task<(HttpStatusCode Status, JsonNode Body)> StoreAsync(string code, string shortName) =>
        await SendAsync(HttpMethod.Post, "/api/dashboard/countries", await Admin(), form: Form(
            ("phone_code", code), ("short_name", shortName), ("continent", "asia"), ("phone_number_limit", "8"),
            ("area[0][lat]", "24.1"), ("area[0][lng]", "46.1"), ("area[1][lat]", "24.2"), ("area[1][lng]", "46.2"),
            ("area[2][lat]", "24.3"), ("area[2][lng]", "46.1"), ("area[3][lat]", "24.2"), ("area[3][lng]", "46.0"),
            ("ar[name]", "دولة " + shortName), ("ar[nationality]", "جنسية"), ("ar[currency]", "عملة"),
            ("en[name]", "Country " + shortName), ("en[nationality]", "National"), ("en[currency]", "CUR"), ("en[slug]", shortName.ToLowerInvariant() + "-slug")),
            image: true);

    private static (string, string)[] Form(params (string, string)[] fields) => fields;

    private static long Id((HttpStatusCode Status, JsonNode Body) response) => response.Body["data"]!["id"]!.GetValue<long>();

    private string Stored(string url) => Path.Combine(api.StorageRoot, "public", url[(url.IndexOf("/storage/", StringComparison.Ordinal) + "/storage/".Length)..].Replace('/', Path.DirectorySeparatorChar));

    private async Task<(HttpStatusCode Status, JsonNode Body)> SendAsync(HttpMethod method, string path, string? token = null, string locale = "en",
        JsonNode? json = null, (string Name, string Value)[]? form = null, bool image = false)
    {
        using var client = api.Factory.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptLanguage.ParseAdd(locale);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (form is not null)
        {
            var multipart = new MultipartFormDataContent();
            foreach (var (name, value) in form)
            {
                multipart.Add(new StringContent(value, Encoding.UTF8), name);
            }

            if (image)
            {
                var file = new ByteArrayContent(Convert.FromBase64String(Png));
                file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                multipart.Add(file, "image", "flag.png");
            }

            request.Content = multipart;
        }
        else if (json is not null)
        {
            request.Content = new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, JsonNode.Parse(text)!);
    }

    private sealed class NoClassification : IDbErrors
    {
        public bool IsRestrictViolation(Exception exception) => false;

        public bool IsUniqueViolation(Exception exception) => false;
    }

    private sealed class UndeletableDisk(IPublicDisk inner) : IPublicDisk
    {
        public void Put(string path, byte[] contents) => inner.Put(path, contents);

        public bool Exists(string path) => inner.Exists(path);

        public byte[]? Read(string path) => inner.Read(path);

        public bool Delete(string path) => throw new IOException("locked");

        public string Url(string path, string requestRoot) => inner.Url(path, requestRoot);
    }

    private sealed class ListLogger(bool enabled) : ILogger<CountryCommandHandlers>
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => enabled;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Warnings += logLevel == LogLevel.Warning ? 1 : 0;
    }
}
