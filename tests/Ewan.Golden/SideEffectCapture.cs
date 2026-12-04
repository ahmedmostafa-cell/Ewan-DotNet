using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ewan.Golden.Json;
using Ewan.Golden.Model;

namespace Ewan.Golden;

/// <summary>
/// The .NET replay's stand-in for the recording capture (design D16, S-012): outbound calls to the captured hosts are
/// recorded as <see cref="SideEffect"/>s the way the capture container logs them and answered 200; Google OAuth fails
/// as it does against the recording capture (its TLS certificate is untrusted), so only business calls are recorded;
/// any other host is refused — a replay never reaches the real network.
/// </summary>
public sealed class SideEffectCapture
{
    private readonly ConcurrentQueue<SideEffect> _captured = new();

    /// <summary>A fresh primary handler forwarding into this capture (HttpClientFactory disposes handlers).</summary>
    public HttpMessageHandler CreateHandler() => new Forwarder(this);

    public IReadOnlyList<SideEffect> Drain()
    {
        var drained = new List<SideEffect>();
        while (_captured.TryDequeue(out var effect))
        {
            drained.Add(effect);
        }

        return drained;
    }

    internal async Task<HttpResponseMessage> HandleAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri ?? throw new HttpRequestException("request without URI");
        if (uri.Host == "oauth2.googleapis.com")
        {
            throw new HttpRequestException("TLS: untrusted certificate (as against the recording capture)");
        }

        if (!RecordingEnvironment.CapturedHosts.Contains(uri.Host))
        {
            throw new HttpRequestException($"{uri.Host} is not a captured host; replays never reach the network");
        }

        var text = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var isJson = CanonicalJson.TryParse(text, out var json);
        _captured.Enqueue(new SideEffect(uri.Host, request.Method.Method, uri.AbsolutePath, isJson ? json : null, isJson ? null : text));
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
    }

    /// <summary>A throwaway Google service-account key (base64 JSON), as the recorder gives Laravel.</summary>
    public static string FakeFirebaseCredentials()
    {
        using var rsa = RSA.Create(2048);
        var json = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["type"] = "service_account",
            ["project_id"] = "ewanapp-119ff",
            ["client_email"] = "golden-recorder@ewan-test.iam.gserviceaccount.com",
            ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(),
        });
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    private sealed class Forwarder(SideEffectCapture capture) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            capture.HandleAsync(request, cancellationToken);
    }
}
