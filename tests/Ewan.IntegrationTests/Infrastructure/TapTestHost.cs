using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.API;
using Ewan.Infrastructure.Payments;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>
/// A stand-in for Tap's charges API (Q-04): <c>GET …/charges/{id}</c> answers the charge registered under that id, else
/// Tap's 404. No network is used.
/// </summary>
public sealed class FakeTap : HttpMessageHandler
{
    public ConcurrentDictionary<string, string> Charges { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<(string Url, string? Auth)> Requests { get; } = new();

    /// <summary>Registers a charge as Tap answers it (with card and customer data the API must not keep).</summary>
    public void Charge(string id, string status, decimal amount, string currency = "SAR") =>
        Charges[id] = string.Create(CultureInfo.InvariantCulture,
            $$$"""{"id":"{{{id}}}","object":"charge","status":"{{{status}}}","amount":{{{amount}}},"currency":"{{{currency}}}","card":{"first_six":"512345","last_four":"0008"},"customer":{"first_name":"Q04"}}""");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!;
        Requests.Enqueue((url.AbsoluteUri, request.Headers.Authorization?.ToString()));
        var id = Uri.UnescapeDataString(url.AbsolutePath[(url.AbsolutePath.LastIndexOf('/') + 1)..]);
        return Task.FromResult(Charges.TryGetValue(id, out var json)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"errors":[{"code":"1143","description":"Charge id is invalid"}]}""") });
    }
}

/// <summary>The fixture's API with Tap verification switched on (<c>Tap:SecretKey</c> set to a test value) against a <see cref="FakeTap"/>.</summary>
public static class TapTestHost
{
    /// <summary>A test-only key: never a real Tap key.</summary>
    public const string Key = "q04-integration-test-key";

    public static WebApplicationFactory<ApiAssemblyMarker> WithTap(this WebApplicationFactory<ApiAssemblyMarker> factory, FakeTap tap)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Tap:SecretKey", Key);
            builder.ConfigureTestServices(services => services.AddHttpClient(TapOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => tap));
        });
    }

    /// <summary>A JSON POST as the app sends it (host ewan.test, Accept-Language, bearer).</summary>
    public static async Task<(HttpStatusCode Status, JsonNode Body)> PostAsync(this WebApplicationFactory<ApiAssemblyMarker> factory, string path, JsonNode json, string token,
        string locale = "en")
    {
        ArgumentNullException.ThrowIfNull(factory);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptLanguage.ParseAdd(locale);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!);
    }
}
