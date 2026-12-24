using System.CommandLine;
using SharedKernel.CommandLine;
using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the site's named measurements from its selected VictoriaMetrics service.</summary>
internal static class MetricCommandLine
{
    /// <summary>Builds the read-only metric observation command.</summary>
    public static Command Create(Func<HttpMessageHandler>? openTransport = null, TimeProvider? clock = null)
    {
        var metrics = new Command("metrics", "Read evidence from a site's declared metrics store.")
        {
            Operation("read", "Print each named reading and its source timestamp as JSON.", false, openTransport, clock),
            Operation("assess", "Assess the site's required observations against its freshness and health rules.", true, openTransport, clock)
        };
        MetricInspectionCommands.Add(metrics, openTransport);
        RecordRunCommandLine.Add(metrics, openTransport, clock);
        AgentUsageExportCommandLine.Add(metrics, openTransport, clock);
        DrillCommandLine.Add(metrics, openTransport, clock);
        return metrics;
    }

    private static Command Operation(string name, string description, bool assess, Func<HttpMessageHandler>? openTransport, TimeProvider? clock)
    {
        var site = new SiteOption("Path to the versioned site YAML.");
        var service = new Option<string>("--service") { Required = true, Description = "VictoriaMetrics service ID." };
        var command = new Command(name, description) { site, service };
        command.SetAction(async (parsed, token) => await Read(parsed, parsed.GetRequiredValue(site), parsed.GetRequiredValue(service), assess, openTransport, clock, token).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Read(ParseResult parsed, string site, string selected, bool assess, Func<HttpMessageHandler>? openTransport, TimeProvider? clock, CancellationToken token)
    {
        var output = parsed.InvocationConfiguration;
        var loaded = await InventoryYamlReader.ReadFile(site, token).ConfigureAwait(false);
        if (loaded.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(output.Error, invalid);
        }

        var service = loaded.Value.Services.OfType<VictoriaMetricsService>().SingleOrDefault(item => item.Id == selected);
        if (service?.Http is null || service.Observations.Count == 0)
        {
            await output.Error.WriteLineAsync("Select a published VictoriaMetrics service with named observations.".AsMemory(), token).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (assess && service.Assessment is null)
        {
            await output.Error.WriteLineAsync("Declare an assessment policy for the selected metrics service.".AsMemory(), token).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var origin = MetricInspectionCommand.Origin(loaded.Value, service)!;
        using var transport = (openTransport ?? OperatorHttp.Handler)();
        using var client = new HttpClient(transport, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };
        var snapshot = await MetricSnapshotReader.Read(client, origin, service.Observations, token).ConfigureAwait(false);
        if (snapshot.TryGetError(out var error))
        {
            return InventoryCommandLine.Report(output.Error, error);
        }

        var readings = snapshot.Value;
        if (assess)
        {
            var result = service.Assessment!.Evaluate(readings, (clock ?? TimeProvider.System).GetUtcNow());
            var report = JsonSerializer.Serialize(result, MetricCommandJsonContext.Default.MetricAssessment);
            await output.Output.WriteLineAsync(report.AsMemory(), token).ConfigureAwait(false);
            return result.Status switch { MetricStatus.Healthy => ToolExitCodes.Success, MetricStatus.Unhealthy => ToolExitCodes.Failed, _ => ToolExitCodes.NoResult };
        }

        var json = JsonSerializer.Serialize(readings, MetricCommandJsonContext.Default.Samples);
        await output.Output.WriteLineAsync(json.AsMemory(), token).ConfigureAwait(false);
        return readings.Values.Any(sample => sample is null) ? ToolExitCodes.NoResult : ToolExitCodes.Success;
    }
}
