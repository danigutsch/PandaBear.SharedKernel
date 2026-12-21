using System.CommandLine;
using System.Net;
using System.Text.Json;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assesses site data through the public command and the native query transport.</summary>
public sealed class MetricAssessmentCommandTests
{
    [Theory]
    [InlineData("nonnegative, below: 12", "3", "100", 0, "Healthy", "Healthy")]
    [InlineData("nonnegative, below: 3", "3", "100", 1, "Unhealthy", "Unhealthy")]
    [InlineData("finite, atLeast: -1", "-1", "100", 0, "Healthy", "Healthy")]
    [InlineData("binary, equal: 1", "3", "100", 2, "Unknown", "Invalid")]
    [InlineData("binary, equal: 1", "1", "54", 2, "Unknown", "Unknown")]
    public async Task Reports_the_declared_policy_result_and_exit_status(string rule, string value, string time, int expected, string status, string signal)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "site.yaml");
        var source = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml"), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(path, source.Replace("nonnegative, below: 12", rule, StringComparison.Ordinal), TestContext.Current.CancellationToken);
        using var native = new TestHttpMessageHandler();
        foreach (var number in new[] { value, time })
        {
            native.EnqueueJson(HttpStatusCode.OK,
                $$$"""{"status":"success","data":{"resultType":"vector","result":[{"metric":{"observation_signal":"queue_depth"},"value":[999,"{{{number}}}"]}]}}""");
        }
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var command = new RootCommand { MetricCommandLine.Create(() => native, new MetricTestClock()) };
        var parsed = command.Parse(["metrics", "assess", "--site", path, "--service", "timeseries"]);

        // Act
        var exit = await parsed.InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(expected);
        using var report = JsonDocument.Parse(output.ToString());
        report.RootElement.GetProperty("signals").GetProperty("queue_depth").GetString().ShouldBe(signal);
        report.RootElement.GetProperty("status").GetString().ShouldBe(status);
        error.ToString().ShouldBeEmpty();
        native.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Requires_a_site_policy_before_opening_a_transport()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "site.yaml");
        var source = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml"), TestContext.Current.CancellationToken);
        var start = source.IndexOf("    assessment:", StringComparison.Ordinal);
        var end = source.IndexOf("    httpNetwork", start, StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, source.Remove(start, end - start), TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var command = new RootCommand { MetricCommandLine.Create(() => throw new InvalidOperationException()) };
        var parsed = command.Parse(["metrics", "assess", "--site", path, "--service", "timeseries"]);

        // Act
        var exit = await parsed.InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(2);
        output.ToString().ShouldBeEmpty();
        error.ToString().ShouldContain("assessment policy", StringComparison.Ordinal);
    }

}
