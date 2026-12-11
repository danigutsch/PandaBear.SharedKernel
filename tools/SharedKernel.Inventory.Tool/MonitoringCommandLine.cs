using System.CommandLine;
using System.Globalization;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Verifies the Gatus and ntfy monitoring paths declared by a site.</summary>
internal static class MonitoringCommandLine
{
    /// <summary>Creates the monitoring verification command and its operator options.</summary>
    internal static Command Create(Func<HttpMessageHandler>? openTransport = null, HeartbeatOperator? heartbeat = null)
    {
        var site = new Option<string>("--site") { Required = true, Description = "Path to the versioned site YAML." };
        var pair = new Option<string>("--pair") { Required = true, Description = "Monitoring pair identifier." };
        var timeout = new NumberOption<double>("--timeout", "Deadline in seconds for each application check.") { DefaultValueFactory = _ => 10 };
        var verify = new Command("verify", "Verify primary and standby Gatus and ntfy through their declared ingress and direct ports.") { site, pair, timeout };
        verify.SetAction((parsed, token) => Run(parsed, parsed.GetRequiredValue(site), parsed.GetRequiredValue(pair),
            parsed.GetValue(timeout), openTransport, token));
        return new Command("monitoring", "Check the site's monitoring applications and push the recovery heartbeat.") { verify, HeartbeatCommandLine.Create(heartbeat) };
    }

    private static async Task<int> Run(ParseResult parsed, string site, string id, double seconds, Func<HttpMessageHandler>? openTransport, CancellationToken token)
    {
        var output = parsed.InvocationConfiguration;
        if (!double.IsFinite(seconds) || seconds <= 0 || seconds > (uint.MaxValue - 1L) / 1000d)
        {
            await output.Error.WriteLineAsync("Supply a finite per-request timeout inside the supported timer range.".AsMemory(), token).ConfigureAwait(false);
            return 1;
        }

        var inventory = await InventoryYamlReader.ReadFile(site, token).ConfigureAwait(false);
        if (inventory.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(output.Error, invalid);
        }

        var pair = inventory.Value.MonitoringPairs.SingleOrDefault(item => item.Id == id);
        if (pair is null)
        {
            await output.Error.WriteLineAsync("Select a declared monitoring pair.".AsMemory(), token).ConfigureAwait(false);
            return 1;
        }

        using var client = new HttpClient((openTransport ?? Open)()) { Timeout = Timeout.InfiniteTimeSpan };
        var failures = 0;
        foreach (var check in MonitoringCheck.For(pair))
        {
            var failure = await check.Verify(client, pair, TimeSpan.FromSeconds(seconds), token).ConfigureAwait(false);
            var writer = failure is null ? output.Output : output.Error;
            var line = string.Create(CultureInfo.InvariantCulture, $"{(failure is null ? "OK" : "FAIL")} {check.Name} {check.Address} {failure}").TrimEnd();
            await writer.WriteLineAsync(line.AsMemory(), token).ConfigureAwait(false);
            if (failure is not null)
            {
                failures++;
            }
        }

        return failures == 0 ? 0 : 1;
    }

    private static HttpClientHandler Open() => new() { AllowAutoRedirect = false, UseCookies = false };
}
