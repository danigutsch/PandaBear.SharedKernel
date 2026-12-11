using System.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Resolves each operator view through a declared site and transport.</summary>
internal static class MetricInspectionCommand
{
    /// <summary>Binds a native read to one declared store and the requested output format.</summary>
    internal static void Add(Command parent, Command command, Func<ParseResult, MetricInspection> getView, Func<HttpMessageHandler>? transport, bool allowJson = true)
    {
        var site = new Option<string>("--site") { Required = true, Description = "Versioned site YAML." };
        var service = new Option<string?>("--service") { Description = "Select a VictoriaMetrics service when multiple stores are declared." };
        var root = new Option<string?>("--root") { Description = "Site root containing mounted rule files. Defaults to the site file's directory." };
        var endpoint = new Option<string?>("--endpoint") { Description = "Explicit HTTP(S) transport endpoint for this invocation." };
        var timeout = new NumberOption<double>("--timeout", "Per-request timeout in seconds.") { DefaultValueFactory = _ => 15 };
        var json = new Option<bool>("--json") { Description = "Print the native result as JSON." };
        foreach (var option in new Option[] { site, service, root, endpoint, timeout })
        {
            command.Options.Add(option);
        }

        if (allowJson)
        {
            command.Options.Add(json);
        }

        command.SetAction(async (parsed, token) =>
        {
            var file = parsed.GetRequiredValue(site);
            var loaded = await InventoryYamlReader.ReadFile(file, token).ConfigureAwait(false);
            if (loaded.TryGetError(out var invalid))
            {
                return InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, invalid);
            }

            var selected = parsed.GetValue(service);
            var choices = loaded.Value.Services.OfType<VictoriaMetricsService>().Where(item => selected is null || item.Id == selected).ToArray();
            var seconds = parsed.GetValue(timeout);
            if (choices.Length != 1 || !double.IsFinite(seconds) || seconds <= 0 || seconds > (uint.MaxValue - 1L) / 1000d)
            {
                await parsed.InvocationConfiguration.Error.WriteLineAsync("REJECTED: select one declared metrics store and a finite positive timeout.".AsMemory(), token).ConfigureAwait(false);
                return 1;
            }

            var origin = Origin(loaded.Value, choices[0]);
            if (parsed.GetValue(endpoint) is { } address && !Uri.TryCreate(address, UriKind.Absolute, out origin))
            {
                await parsed.InvocationConfiguration.Error.WriteLineAsync("REJECTED: supply an absolute metrics endpoint.".AsMemory(), token).ConfigureAwait(false);
                return 1;
            }
            using var client = new HttpClient((transport ?? MetricCommandLine.OpenHandler)()) { Timeout = Timeout.InfiniteTimeSpan };
            var runner = new MetricInspectionRunner(client, TimeSpan.FromSeconds(seconds), parsed.InvocationConfiguration.Output, parsed.InvocationConfiguration.Error);
            return await runner.Run(() => getView(parsed), choices[0], origin,
                parsed.GetValue(root) ?? Path.GetDirectoryName(Path.GetFullPath(file))!,
                allowJson && parsed.GetValue(json), token).ConfigureAwait(false);
        });
        parent.Add(command);
    }

    /// <summary>Resolves the declared listener through the selected service host and network.</summary>
    internal static Uri? Origin(InfrastructureInventory.Inventory inventory, VictoriaMetricsService service)
    {
        if (service.Http is not { } http)
        {
            return null;
        }

        var host = inventory.Hosts.Single(item => item.Id == service.Host);
        var address = host.Addresses.Single(entry => entry.NetworkId == http.Network);
        return new UriBuilder("http", address.Value, http.Port).Uri;
    }
}
