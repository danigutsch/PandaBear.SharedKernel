using System.CommandLine;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Verifies the Gatus and ntfy monitoring paths declared by a site.</summary>
internal static class MonitoringCommandLine
{
    /// <summary>Creates the monitoring verification command and its operator options.</summary>
    public static Command Create(Func<HttpMessageHandler>? openTransport = null, HeartbeatOperator? heartbeat = null)
    {
        var site = new SiteOption("Path to the versioned site YAML.");
        var pair = new Option<string>("--pair") { Required = true, Description = "Monitoring pair identifier." };
        var timeout = new NumberOption<double>("--timeout", "Deadline in seconds for each application check.") { DefaultValueFactory = _ => 10 };
        var verify = new Command("verify", "Verify primary and standby Gatus and ntfy through their declared ingress and direct ports.") { site, pair, timeout };
        verify.SetAction(async (parsed, token) => await Run(parsed, parsed.GetRequiredValue(site), parsed.GetRequiredValue(pair),
            parsed.GetValue(timeout), openTransport, token).ConfigureAwait(false));
        return new Command("monitoring", "Check the site's monitoring applications and push the recovery heartbeat.") { verify, HeartbeatCommandLine.Create(heartbeat) };
    }

    private static async Task<int> Run(ParseResult parsed, string site, string id, double seconds, Func<HttpMessageHandler>? openTransport, CancellationToken token)
    {
        var output = parsed.InvocationConfiguration;
        if (!double.IsFinite(seconds) || seconds <= 0 || seconds > (uint.MaxValue - 1L) / 1000d)
        {
            await output.Error.WriteLineAsync("Supply a finite per-request timeout inside the supported timer range.".AsMemory(), token).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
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
            return ToolExitCodes.NoResult;
        }

        using var client = OperatorHttp.Client(openTransport);
        var report = new SmokeReport(output, token);
        foreach (var check in MonitoringCheck.For(pair))
        {
            await report.Add(await check.Verify(client, pair, TimeSpan.FromSeconds(seconds), token).ConfigureAwait(false)).ConfigureAwait(false);
        }

        return report.ExitCode;
    }
}
