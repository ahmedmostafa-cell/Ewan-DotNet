using System.Data.Common;
using System.Net;
using System.Text;
using Ewan.Golden;
using Ewan.Golden.Model;
using StackExchange.Redis;

namespace Ewan.ContractTests.Replay;

/// <summary>The runner end-to-end with a scripted HTTP side: JSON bodies, captures carried into later steps.</summary>
[Trait("Category", "S003")]
[Collection(ReplayGroup.Name)]
public sealed class HarnessRunnerTests(DotNetTarget db) : IClassFixture<DotNetTarget>
{
    [Fact]
    public async Task Json_responses_and_captures_flow_through_the_runner()
    {
        var handler = new ScriptedHandler();
        var target = new ScriptedTarget(db, new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") });
        var scenario = new Scenario("S-003", "POST /login", "capture", "minimal",
        [
            new ScenarioStep("POST", "/login", Captures: new Dictionary<string, string> { ["token"] = "data.token" }),
            new ScenarioStep("GET", "/me", new Dictionary<string, string> { ["Authorization"] = "Bearer {{token}}" }),
        ]);

        var results = await ScenarioRunner.RunAsync(scenario, "", target, TestContext.Current.CancellationToken);

        results.Should().HaveCount(2);
        results[0].Body!["data"]!["token"]!.GetValue<string>().Should().Be("T-123");
        results[1].TextBody.Should().Be("Bearer T-123");
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri!.AbsolutePath == "/login"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"data":{"token":"T-123"}}""", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.Headers.Authorization!.ToString()) });
    }

    private sealed class ScriptedTarget(DotNetTarget inner, HttpClient http) : IScenarioTarget
    {
        public HttpClient Http => http;

        public IConnectionMultiplexer Redis => inner.Redis;

        public Task<DbConnection> OpenDatabaseAsync(CancellationToken cancellationToken) => inner.OpenDatabaseAsync(cancellationToken);

        public Task ResetAsync(string seedSql, CancellationToken cancellationToken) => inner.ResetAsync(seedSql, cancellationToken);

        public Task<IReadOnlyList<SideEffect>> DrainSideEffectsAsync(CancellationToken cancellationToken) => inner.DrainSideEffectsAsync(cancellationToken);
    }
}
