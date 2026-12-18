using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Documentation.Tool;

/// <summary>
/// Runs the queries of provisioned Grafana dashboards through the Grafana datasource proxy and judges the result with
/// <see cref="GrafanaVerification"/>.
/// </summary>
internal sealed class GrafanaQueryVerifier(HttpClient http, Uri grafana, long nowUnixSeconds, TextWriter output, TextWriter error)
{
    private const string DataMode = "data";
    private const string IdleMode = "idle-ok";

    private readonly string _grafana = grafana.ToString().TrimEnd('/');

    /// <summary>Creates the HTTP client, sending Basic credentials only over https or to a loopback address.</summary>
    public static HttpClient CreateClient(Uri grafana, string? user, string? password)
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        if (!string.IsNullOrEmpty(user) && (grafana.Scheme == Uri.UriSchemeHttps || grafana.IsLoopback))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
        }

        return client;
    }

    /// <summary>Verifies every file-provisioned dashboard, or only the one with <paramref name="dashboardUid"/>.</summary>
    /// <param name="dashboardUid">The UID to verify, or <see langword="null"/> for all.</param>
    /// <param name="checkedIn">Dashboard files whose targets the live dashboards must equal, keyed by UID. Dashboards not listed are verified from their live definition.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The titles of the failed verifications.</returns>
    public async Task<IReadOnlyList<string>> Verify(
        string? dashboardUid, IReadOnlyDictionary<string, JsonDocument> checkedIn, CancellationToken cancellationToken)
    {
        var uids = dashboardUid is not null
            ? [dashboardUid]
            : await ListProvisionedUids(checkedIn, cancellationToken).ConfigureAwait(false);
        var failures = new List<string>();
        foreach (var uid in uids)
        {
            await VerifyDashboard(uid, checkedIn, failures, cancellationToken).ConfigureAwait(false);
        }

        await output.WriteLineAsync((failures.Count == 0 ? "All panel queries verified." : $"\n{failures.Count} failed verification(s)").AsMemory(), cancellationToken).ConfigureAwait(false);
        return failures;
    }

    private async Task<IReadOnlyList<string>> ListProvisionedUids(
        IReadOnlyDictionary<string, JsonDocument> checkedIn, CancellationToken cancellationToken)
    {
        using var search = await Get($"{_grafana}/api/search?type=dash-db&limit=5000", cancellationToken).ConfigureAwait(false);
        var live = search.RootElement.ValueKind == JsonValueKind.Array
            ? search.RootElement.EnumerateArray().Select(item => item.GetProperty("uid").GetString()!)
            : [];
        return [.. live.Concat(checkedIn.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    private async Task VerifyDashboard(
        string uid, IReadOnlyDictionary<string, JsonDocument> checkedIn, List<string> failures, CancellationToken cancellationToken)
    {
        using var response = await Get($"{_grafana}/api/dashboards/uid/{Uri.EscapeDataString(uid)}", cancellationToken).ConfigureAwait(false);
        var root = response.RootElement;
        var provisioned = root.TryGetProperty("dashboard", out var dashboard)
            && root.TryGetProperty("meta", out var meta)
            && meta.TryGetProperty("provisioned", out var fromFile)
            && fromFile.ValueKind == JsonValueKind.True;
        var observed = provisioned ? ReadTargets(dashboard) : [];
        var expected = provisioned && checkedIn.TryGetValue(uid, out var file) ? ReadTargets(file.RootElement) : observed;
        var status = GrafanaVerification.CheckProvisioning(provisioned, expected, observed);
        if (status != GrafanaProvisioningStatus.Current)
        {
            await error.WriteLineAsync((status == GrafanaProvisioningStatus.NotProvisioned
                ? $"FAIL {uid} requires a file-provisioned dashboard."
                : $"FAIL {uid} has panel targets that differ from the checked-in dashboard.").AsMemory(), cancellationToken).ConfigureAwait(false);
            failures.Add(uid);
            return;
        }

        foreach (var target in observed)
        {
            var observation = await RunTarget(target, cancellationToken).ConfigureAwait(false);
            var passed = observation.Passes(requireData: target.VerificationMode != IdleMode);
            await output.WriteLineAsync(($"{(passed ? "ok  " : "FAIL")} {uid}/{target.Title} [{target.RefId}] series={observation.SeriesCount} mode={target.VerificationMode}").AsMemory(), cancellationToken).ConfigureAwait(false);
            if (!passed)
            {
                failures.Add($"{uid}/{target.Title}");
            }
        }
    }

    /// <summary>Reads the query targets of a dashboard, skipping row and text panels.</summary>
    public static List<GrafanaQueryTarget> ReadTargets(JsonElement dashboard)
    {
        var targets = new List<GrafanaQueryTarget>();
        foreach (var panel in dashboard.GetProperty("panels").EnumerateArray())
        {
            if (panel.GetProperty("type").GetString() is "row" or "text")
            {
                continue;
            }

            var panelId = panel.GetProperty("id").GetInt32();
            var title = panel.GetProperty("title").GetString()!;
            var mode = panel.TryGetProperty("verify", out var verify) ? verify.GetString() ?? DataMode : DataMode;
            foreach (var target in panel.GetProperty("targets").EnumerateArray())
            {
                var datasource = target.TryGetProperty("datasource", out var own) ? own : panel.GetProperty("datasource");
                var query = target.TryGetProperty("expr", out var expr) ? expr : target.GetProperty("query");
                targets.Add(new GrafanaQueryTarget(
                    panelId,
                    title,
                    target.GetProperty("refId").GetString()!,
                    datasource.GetProperty("type").GetString()!,
                    datasource.GetProperty("uid").GetString()!,
                    query.GetString()!,
                    mode));
            }
        }

        return targets;
    }

    private async Task<GrafanaQueryObservation> RunTarget(GrafanaQueryTarget target, CancellationToken cancellationToken)
    {
        var proxy = $"{_grafana}/api/datasources/proxy/uid/{Uri.EscapeDataString(target.DatasourceUid)}";
        switch (target.DatasourceType)
        {
            case "prometheus":
                var promQuery = target.Query.Replace("$service", ".*", StringComparison.Ordinal)
                    .Replace("$__rate_interval", "5m", StringComparison.Ordinal)
                    .Replace("$__interval", "1m", StringComparison.Ordinal)
                    .Replace("$__range", "1h", StringComparison.Ordinal);
                using (var response = await Get($"{proxy}/api/v1/query?query={Uri.EscapeDataString(promQuery)}", cancellationToken).ConfigureAwait(false))
                {
                    return new GrafanaQueryObservation(
                        response.RootElement.GetProperty("status").GetString() == "success",
                        response.RootElement.GetProperty("data").GetProperty("result").GetArrayLength());
                }

            case "loki":
                var lokiQuery = target.Query.Replace("$__auto", "5m", StringComparison.Ordinal)
                    .Replace("$__range", "1h", StringComparison.Ordinal);
                var lokiUrl = $"{proxy}/loki/api/v1/query_range?query={Uri.EscapeDataString(lokiQuery)}"
                    + $"&start={(nowUnixSeconds - 3600) * 1_000_000_000}&end={nowUnixSeconds * 1_000_000_000}&limit=1";
                using (var response = await Get(lokiUrl, cancellationToken).ConfigureAwait(false))
                {
                    return new GrafanaQueryObservation(
                        response.RootElement.GetProperty("status").GetString() == "success",
                        response.RootElement.GetProperty("data").GetProperty("result").GetArrayLength());
                }

            case "tempo":
                var tempoUrl = $"{proxy}/api/search?q={Uri.EscapeDataString(target.Query)}&start={nowUnixSeconds - 3600}&end={nowUnixSeconds}&limit=1";
                using (var response = await Get(tempoUrl, cancellationToken).ConfigureAwait(false))
                {
                    var failed = response.RootElement.TryGetProperty("status", out var status) && status.GetString() == "error";
                    return new GrafanaQueryObservation(
                        !failed, response.RootElement.TryGetProperty("traces", out var traces) ? traces.GetArrayLength() : 0);
                }

            default:
                throw new InvalidOperationException($"Unknown datasource type {target.DatasourceType}.");
        }
    }

    private async Task<JsonDocument> Get(string url, CancellationToken cancellationToken)
    {
        var address = new Uri(url, UriKind.Absolute);
        using var response = await http.GetAsync(address, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }

        await error.WriteLineAsync(($"HTTP {(int)response.StatusCode} from {address.AbsolutePath}.").AsMemory(), cancellationToken).ConfigureAwait(false);
        return JsonDocument.Parse("""{"status":"error","data":{"result":[]},"traces":[]}""");
    }
}
