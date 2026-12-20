using System.CommandLine;
using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Reads evidence through the site-selected address, socket and query.</summary>
public sealed class MetricCommandTests
{
    [Theory]
    [InlineData("complete", 0)]
    [InlineData("empty", 2)]
    [InlineData("forbidden", 2)]
    [InlineData("unknown", 2)]
    [InlineData("missing-site", 2)]
    [InlineData("internal", 2)]
    [InlineData("undeclared", 2)]
    public async Task Publishes_only_verified_readings_from_the_selected_store(string scenario, int exitCode)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var site = Path.Join(root.Path, "site.yaml");
        var source = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml"), TestContext.Current.CancellationToken);
        var yaml = source.ReplaceLineEndings("\n");
        if (scenario == "internal")
        {
            yaml = yaml.Replace("    httpNetwork: transport\n    httpPort: 8431\n", "", StringComparison.Ordinal);
        }
        else if (scenario == "undeclared")
        {
            yaml = yaml.Replace("    observations:\n      queue_depth: 'queue_items{job=\"warehouse\"}'\n", "", StringComparison.Ordinal);
        }

        if (scenario != "missing-site")
        {
            await File.WriteAllTextAsync(site, yaml, TestContext.Current.CancellationToken);
        }

        using var native = new TestHttpMessageHandler();
        if (scenario == "forbidden")
        {
            native.EnqueueJson(HttpStatusCode.Forbidden, "private response");
        }
        else
        {
            const string empty = """{"status":"success","data":{"resultType":"vector","result":[]}}""";
            const string measured = """{"status":"success","data":{"resultType":"vector","result":[{"metric":{"observation_signal":"queue_depth"},"value":[999,"3"]}]}}""";
            const string timestamp = """{"status":"success","data":{"resultType":"vector","result":[{"metric":{"observation_signal":"queue_depth"},"value":[999,"125.25"]}]}}""";
            native.EnqueueJson(HttpStatusCode.OK, scenario == "empty" ? empty : measured);
            native.EnqueueJson(HttpStatusCode.OK, timestamp);
        }

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var rootCommand = new RootCommand { MetricCommandLine.Create(() => native) };
        var parsed = rootCommand.Parse(["metrics", "read", "--site", site, "--service", scenario == "unknown" ? "journal" : "timeseries"]);

        // Act
        var exit = await parsed.InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(exitCode);
        if (scenario is not ("complete" or "empty"))
        {
            output.ToString().ShouldBeEmpty();
            error.ToString().ShouldNotBeEmpty();
            error.ToString().ShouldNotContain("private response", StringComparison.Ordinal);
            native.Requests.Count.ShouldBe(scenario == "forbidden" ? 1 : 0);
            return;
        }

        native.Requests.Count.ShouldBe(2);
        var valueRequest = native.Requests[0].Message.RequestUri!;
        valueRequest.GetLeftPart(UriPartial.Path).ShouldBe("http://192.0.2.83:8431/api/v1/query");
        Uri.UnescapeDataString(valueRequest.Query).ShouldContain("queue_items{job=\"warehouse\"}", StringComparison.Ordinal);
        var expected = scenario == "empty" ? """{"queue_depth":null}""" : """{"queue_depth":{"value":3,"timestamp":125.25}}""";
        output.ToString().Trim().ShouldBe(expected);
        error.ToString().ShouldBeEmpty();
    }
}
