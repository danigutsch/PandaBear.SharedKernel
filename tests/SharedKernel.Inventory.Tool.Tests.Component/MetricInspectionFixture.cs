using System.CommandLine;
using System.Net;
using System.Text;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Provides the native response and command fixture for database inspection.</summary>
internal static class MetricInspectionFixture
{
    /// <summary>Wraps a native read result in the VictoriaMetrics API envelope.</summary>
    internal static HttpResponseMessage Reply(string data) => new(HttpStatusCode.OK)
    {
        Content = new StringContent("{\"status\":\"success\",\"data\":" + data + "}", Encoding.UTF8, "application/json")
    };

    /// <summary>Builds a scalar-valued native archive vector with optional roster membership.</summary>
    internal static string ArchiveRow(string? value, string? archive = null)
    {
        if (value is null)
        {
            return """{"resultType":"vector","result":[]}""";
        }

        var labels = archive is null ? "{}" : "{\"archive\":\"" + archive + "\"}";
        return $$"""{"resultType":"vector","result":[{"metric":{{labels}},"value":[10,"{{value}}"]}]}""";
    }

    /// <summary>Invokes a metric view through the original site-aware command parser and transport.</summary>
    internal static async Task<(int Exit, string Output, string Error)> Invoke(TestHttpMessageHandler native, string[] args, string? site = null)
    {
        site ??= Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");
        var root = new RootCommand { MetricCommandLine.Create(() => native) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var code = await root.Parse(["metrics", .. args, "--site", site]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (code, output.ToString(), error.ToString());
    }
}
