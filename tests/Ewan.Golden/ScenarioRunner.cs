
using System.Text;
using System.Text.Json.Nodes;
using Ewan.Golden.Comparison;
using Ewan.Golden.Json;
using Ewan.Golden.Model;
using Ewan.Golden.Normalisation;

namespace Ewan.Golden;

/// <summary>Runs a scenario's steps against a target and returns normalised observations (shared by record + replay).</summary>
public static partial class ScenarioRunner
{
    public static async Task<IReadOnlyList<StepResult>> RunAsync(
        Scenario scenario,
        IScenarioTarget target,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(target);
        await target.ResetAsync(scenario.Seed, cancellationToken).ConfigureAwait(false);
        await target.DrainSideEffectsAsync(cancellationToken).ConfigureAwait(false);

        var normaliser = new Normaliser(RecordingEnvironment.JwtSecret);
        var captures = new Dictionary<string, string>(StringComparer.Ordinal);
        var results = new List<StepResult>();

        for (var index = 0; index < scenario.Steps.Count; index++)
        {
            var step = scenario.Steps[index];
            using var request = BuildRequest(step, captures);
            using var response = await target.Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            var sideEffects = await target.DrainSideEffectsAsync(cancellationToken).ConfigureAwait(false);

            var isJson = CanonicalJson.TryParse(text, out var body);
            var headers = ContractHeaders.Select(response.Headers.Concat(response.Content.Headers));
            var raw = new StepResult(
                (int)response.StatusCode,
                headers,
                isJson ? body : null,
                isJson ? null : text,
                sideEffects);

            Capture(step, body, captures);
            results.Add(normaliser.Normalise(raw, index, scenario.Rules ?? []));
        }

        return results;
    }

    internal static HttpRequestMessage BuildRequest(ScenarioStep step, IReadOnlyDictionary<string, string> captures)
    {
        var request = new HttpRequestMessage(new HttpMethod(step.Method), Substitute(step.Path, captures));
        request.Headers.Host = RecordingEnvironment.Host;
        foreach (var (name, value) in step.Headers ?? new Dictionary<string, string>())
        {
            request.Headers.TryAddWithoutValidation(name, Substitute(value, captures));
        }

        if (step.Json is not null)
        {
            request.Content = new StringContent(Substitute(step.Json.ToJsonString(), captures), Encoding.UTF8, "application/json");
        }
        else if (step.Form is not null)
        {
            var form = new MultipartFormDataContent("ewan-golden-boundary");
            foreach (var field in step.Form)
            {
                form.Add(new StringContent(Substitute(field.Value, captures)), field.Name);
            }

            request.Content = form;
        }

        return request;
    }

    /// <summary>
    /// Replaces <c>{{capture}}</c> values, the <c>{{jwt:&lt;userId&gt;}}</c> fixture-token macro and the
    /// <c>{{repeat:&lt;char&gt;:&lt;count&gt;}}</c> macro (large bodies without committing large files).
    /// </summary>
    internal static string Substitute(string value, IReadOnlyDictionary<string, string> captures)
    {
        foreach (var (name, captured) in captures)
        {
            value = value.Replace("{{" + name + "}}", captured, StringComparison.Ordinal);
        }

        value = JwtMacro().Replace(value, m => JwtValidator.Mint(m.Groups[1].Value, RecordingEnvironment.JwtSecret));
        return RepeatMacro().Replace(value, m => new string(m.Groups[1].Value[0], int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\{\{jwt:(\d+)\}\}")]
    private static partial System.Text.RegularExpressions.Regex JwtMacro();

    [System.Text.RegularExpressions.GeneratedRegex(@"\{\{repeat:(.):(\d+)\}\}")]
    private static partial System.Text.RegularExpressions.Regex RepeatMacro();

    internal static void Capture(ScenarioStep step, JsonNode? body, Dictionary<string, string> captures)
    {
        foreach (var (name, path) in step.Captures ?? new Dictionary<string, string>())
        {
            JsonNode? node = body;
            foreach (var segment in path.Split('.'))
            {
                node = node switch
                {
                    JsonObject obj when obj.TryGetPropertyValue(segment, out var child) => child,
                    JsonArray list when int.TryParse(segment, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index) && index < list.Count => list[index],
                    _ => null,
                };
            }

            captures[name] = node is JsonValue value ? value.ToString() : throw new InvalidOperationException($"capture {name}: path '{path}' not found");
        }
    }
}
