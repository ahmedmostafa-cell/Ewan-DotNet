using System.Net;
using Ewan.Application.Payments;
using Ewan.Infrastructure.Payments;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ewan.UnitTests.Payments;

/// <summary>
/// Q-04 (QC F114, escalation E1, BA-04): Tap charge verification behind <c>Tap:SecretKey</c>. Off: today's behaviour (trusted,
/// flagged). On: only a captured charge for the same amount and currency pays. The gateway is driven by a fake handler; no
/// network is used.
/// </summary>
[Trait("Category", "Q04")]
public sealed class TapVerificationTests
{
    private const string TestKey = "q04-unit-test-key";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TapCharge Charge(string status = "CAPTURED", decimal amount = 115.5m, string currency = "SAR") => new("chg_1", status, amount, currency, "{}");

    [Fact]
    public void Without_a_key_every_amount_is_trusted_and_flagged()
    {
        var off = new TapLookup(false, null, "SAR");

        (off.Pays(1m), off.Pays(999999m), off.NeedsReview, off.MoneyTaken, off.Captured).Should().Be((true, true, true, true, false));
    }

    [Fact]
    public void With_a_key_only_a_captured_charge_for_the_same_amount_and_currency_pays()
    {
        var captured = new TapLookup(true, Charge(), "SAR");
        (captured.Pays(115.5m), captured.Pays(115.50m), captured.Pays(115.49m), captured.Pays(116m), captured.NeedsReview, captured.MoneyTaken)
            .Should().Be((true, true, false, false, false, true));

        new TapLookup(true, Charge(status: "captured"), "SAR").Pays(115.5m).Should().BeTrue("Tap's status is compared case-insensitively");
        new TapLookup(true, Charge(currency: "sar"), "SAR").Pays(115.5m).Should().BeTrue();
        new TapLookup(true, Charge(currency: "KWD"), "SAR").Pays(115.5m).Should().BeFalse("another currency is another amount");

        foreach (var status in new[] { "INITIATED", "DECLINED", "FAILED", "CANCELLED", "ABANDONED" })
        {
            var refused = new TapLookup(true, Charge(status: status), "SAR");
            (refused.Pays(115.5m), refused.Captured, refused.MoneyTaken).Should().Be((false, false, false), status);
        }

        var unknown = new TapLookup(true, null, "SAR");
        (unknown.Pays(115.5m), unknown.Captured, unknown.MoneyTaken, unknown.NeedsReview).Should().Be((false, false, false, false));
    }

    [Fact]
    public async Task The_verifier_asks_tap_only_when_a_key_is_configured()
    {
        var off = new StubGateway(false, Charge());
        var trusted = await new TapVerifier(off, NullLogger<TapVerifier>.Instance).LookUpAsync("tok_1", Ct);
        (trusted.Enabled, trusted.Charge, off.Asked).Should().Be((false, null, 0));

        var on = new StubGateway(true, Charge());
        var verified = await new TapVerifier(on, NullLogger<TapVerifier>.Instance).LookUpAsync("chg_1", Ct);
        (verified.Enabled, verified.Captured, on.Asked).Should().Be((true, true, 1));

        var missing = await new TapVerifier(new StubGateway(true, null), NullLogger<TapVerifier>.Instance).LookUpAsync("tok_1", Ct);
        (missing.Enabled, missing.Charge).Should().Be((true, null));

        var declined = await new TapVerifier(new StubGateway(true, Charge(status: "DECLINED")), NullLogger<TapVerifier>.Instance).LookUpAsync("chg_2", Ct);
        declined.Captured.Should().BeFalse();
    }

    [Fact]
    public async Task The_gateway_gets_the_charge_with_the_secret_key_and_keeps_only_the_checked_fields()
    {
        var handler = new FakeTap(_ => (HttpStatusCode.OK,
            """{"id":"chg_TS01","object":"charge","status":"CAPTURED","amount":115.5,"currency":"SAR","card":{"first_six":"512345"},"customer":{"email":"a@b.c"}}"""));
        var gateway = Gateway(handler);

        var charge = await gateway.FindChargeAsync("chg_TS01", Ct);

        charge.Should().Be(new TapCharge("chg_TS01", "CAPTURED", 115.5m, "SAR", """{"id":"chg_TS01","status":"CAPTURED","amount":115.5,"currency":"SAR"}"""));
        handler.Requests.Should().ContainSingle().Which.Should().Be(("GET", "https://api.tap.company/v2/charges/chg_TS01", "Bearer " + TestKey));
        (gateway.Enabled, gateway.Currency).Should().Be((true, "SAR"));
    }

    [Fact]
    public async Task A_string_amount_is_read()
    {
        var handler = new FakeTap(_ => (HttpStatusCode.OK, """{"id":"chg_2","status":"CAPTURED","amount":"20.00","currency":"SAR"}"""));

        (await Gateway(handler).FindChargeAsync("chg_2", Ct))!.Amount.Should().Be(20m);
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("chg/../../customers")]
    [InlineData("chg_1?expand=all")]
    [InlineData("chg 1")]
    [InlineData("chg_1\n")]
    public async Task An_id_that_is_not_a_tap_id_is_never_sent_with_the_key(string id)
    {
        var handler = new FakeTap(_ => (HttpStatusCode.OK, """{"id":"chg_1","status":"CAPTURED","amount":1,"currency":"SAR"}"""));

        (await Gateway(handler).FindChargeAsync(id, Ct)).Should().BeNull();
        handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, """{"errors":[{"code":"1143","description":"Charge id is invalid"}]}""")]
    [InlineData(HttpStatusCode.Unauthorized, """{"errors":[{"code":"2107"}]}""")]
    [InlineData(HttpStatusCode.InternalServerError, "oops")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, """{"status":"CAPTURED","amount":1,"currency":"SAR"}""")]
    [InlineData(HttpStatusCode.OK, """{"id":5,"status":"CAPTURED","amount":1,"currency":"SAR"}""")]
    [InlineData(HttpStatusCode.OK, """{"id":"chg","amount":1,"currency":"SAR"}""")]
    [InlineData(HttpStatusCode.OK, """{"id":"chg","status":"CAPTURED","amount":1}""")]
    [InlineData(HttpStatusCode.OK, """{"id":"chg","status":"CAPTURED","currency":"SAR"}""")]
    [InlineData(HttpStatusCode.OK, """{"id":"chg","status":"CAPTURED","amount":"ten","currency":"SAR"}""")]
    [InlineData(HttpStatusCode.OK, """{"id":"chg","status":"CAPTURED","amount":true,"currency":"SAR"}""")]
    public async Task Anything_but_a_readable_charge_is_no_charge(HttpStatusCode status, string body) =>
        (await Gateway(new FakeTap(_ => (status, body))).FindChargeAsync("chg_x", Ct)).Should().BeNull();

    [Fact]
    public async Task A_network_failure_or_a_slow_tap_is_no_charge_but_the_callers_cancellation_is_not_swallowed()
    {
        (await Gateway(new FakeTap(_ => throw new HttpRequestException("down"))).FindChargeAsync("chg_x", Ct)).Should().BeNull();

        var slow = new FakeTap(_ => (HttpStatusCode.OK, "{}"), delay: TimeSpan.FromSeconds(30));
        var options = new TapOptions { SecretKey = TestKey, Timeout = TimeSpan.FromMilliseconds(50) };
        (await new TapGateway(new Factory(slow), options, NullLogger<TapGateway>.Instance).FindChargeAsync("chg_x", Ct)).Should().BeNull();

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await FluentActions.Awaiting(() => Gateway(slow).FindChargeAsync("chg_x", cancelled.Token)).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Without_a_key_tap_is_never_asked()
    {
        var handler = new FakeTap(_ => (HttpStatusCode.OK, "{}"));
        var off = new TapGateway(new Factory(handler), new TapOptions { SecretKey = " " }, NullLogger<TapGateway>.Instance);

        (off.Enabled, await off.FindChargeAsync("chg_1", Ct)).Should().Be((false, (TapCharge?)null));
        handler.Requests.Should().BeEmpty();
        await FluentActions.Awaiting(() => off.FindChargeAsync(null!, Ct)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void The_options_default_to_taps_api_in_riyals_with_a_ten_second_limit()
    {
        var options = new TapOptions();

        (options.SecretKey, options.BaseUrl.AbsoluteUri, options.Currency, options.Timeout).Should().Be(("", "https://api.tap.company/v2/", "SAR", TimeSpan.FromSeconds(10)));
    }

    private static TapGateway Gateway(FakeTap handler) => new(new Factory(handler), new TapOptions { SecretKey = TestKey }, NullLogger<TapGateway>.Instance);

    private sealed class StubGateway(bool enabled, TapCharge? charge) : ITapGateway
    {
        public int Asked { get; private set; }

        public bool Enabled => enabled;

        public string Currency => "SAR";

        public Task<TapCharge?> FindChargeAsync(string chargeId, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(charge);
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    /// <summary>A Tap stand-in: answers each request with <paramref name="respond"/> after an optional delay and records it.</summary>
    private sealed class FakeTap(Func<HttpRequestMessage, (HttpStatusCode Status, string Body)> respond, TimeSpan? delay = null) : HttpMessageHandler
    {
        public List<(string Method, string Url, string Auth)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.Method.Method, request.RequestUri!.AbsoluteUri, request.Headers.Authorization!.ToString()));
            if (delay is { } wait)
            {
                await Task.Delay(wait, cancellationToken);
            }

            var (status, body) = respond(request);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }
}
