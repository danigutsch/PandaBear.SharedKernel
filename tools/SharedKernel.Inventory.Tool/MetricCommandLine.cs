using System.CommandLine;
using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the site's named measurements from its selected VictoriaMetrics service.</summary>
internal static class MetricCommandLine
{
    /// <summary>Builds the read-only metric observation command.</summary>
    internal static Command Create(Func<HttpMessageHandler>? openTransport = null)
    {
        var site = new Option<string>("--site") { Required = true, Description = "Path to the versioned site YAML." };
        var service = new Option<string>("--service") { Required = true, Description = "VictoriaMetrics service ID." };
        var read = new Command("read", "Print each named reading and its source timestamp as JSON.") { site, service };
        read.SetAction((parsed, token) => Read(parsed, parsed.GetRequiredValue(site), parsed.GetRequiredValue(service), openTransport, token));
        return new Command("metrics", "Read evidence from a site's declared metrics store.") { read };
    }

    private static async Task<int> Read(ParseResult parsed, string site, string selected, Func<HttpMessageHandler>? openTransport, CancellationToken token)
    {
        var output = parsed.InvocationConfiguration;
        var loaded = await InventoryYamlReader.ReadFile(site, token).ConfigureAwait(false);
        if (loaded.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(output.Error, invalid);
        }

        var service = loaded.Value.Services.OfType<VictoriaMetricsService>().SingleOrDefault(item => item.Id == selected);
        if (service?.Http is not { } http || service.Observations.Count == 0)
        {
            await output.Error.WriteLineAsync("Select a published VictoriaMetrics service with named observations.".AsMemory(), token).ConfigureAwait(false);
            return 1;
        }

        var host = loaded.Value.Hosts.Single(item => item.Id == service.Host);
        var address = host.Addresses.Single(entry => entry.NetworkId == http.Network);
        var origin = new UriBuilder("http", address.Value, http.Port).Uri;
        using var transport = (openTransport ?? OpenHandler)();
        using var client = new HttpClient(transport, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };
        var snapshot = await MetricSnapshotReader.Read(client, origin, service.Observations, token).ConfigureAwait(false);
        if (snapshot.TryGetError(out var error))
        {
            return InventoryCommandLine.Report(output.Error, error);
        }

        var readings = snapshot.Value;
        var json = JsonSerializer.Serialize(readings, MetricCommandJsonContext.Default.Samples);
        await output.Output.WriteLineAsync(json.AsMemory(), token).ConfigureAwait(false);
        return readings.Values.Any(sample => sample is null) ? 2 : 0;
    }

    private static HttpClientHandler OpenHandler() => new() { AllowAutoRedirect = false, UseCookies = false };
}
