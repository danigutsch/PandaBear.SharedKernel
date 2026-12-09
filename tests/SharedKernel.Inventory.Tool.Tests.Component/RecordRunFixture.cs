using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>metrics record-run</c> against a fake store, a state file in a temporary directory and a clock the test moves.</summary>
internal sealed class RecordRunFixture : IDisposable
{
    /// <summary>A synthetic declaration whose state file is in a directory that does not exist yet.</summary>
    internal const string Declaration = """
        version: 1
        pushUrl: http://metrics.example.test:8428/api/v1/import/prometheus
        stateFile: state/apply-lanes.json
        prefix: homelab_apply_lane
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the fake store.</summary>
    internal FakeMetricsStore Store { get; } = new();

    /// <summary>Gets the clock.</summary>
    internal RecordRunClock Clock { get; } = new();

    /// <summary>Gets or sets the deadline of the push.</summary>
    internal TimeSpan? Deadline { get; set; }

    /// <summary>Gets the path of the state file.</summary>
    internal string StatePath => Path.Join(directory.Path, "state", "apply-lanes.json");

    /// <summary>Gets the path of a file under the temporary directory.</summary>
    /// <param name="name">The relative name.</param>
    internal string PathOf(string name) => Path.Join(directory.Path, name);

    /// <summary>Reads the state file.</summary>
    internal JsonObject State() => JsonNode.Parse(File.ReadAllText(StatePath))!.AsObject();

    /// <summary>Runs one command and returns the exit code, parsed report and both streams.</summary>
    /// <param name="arguments">The arguments after <c>record-run --site</c> and the declaration path.</param>
    /// <param name="declaration">The declaration text.</param>
    internal async Task<(int Exit, JsonObject? Report, string Error)> Run(string[] arguments, string declaration = Declaration)
    {
        var path = Path.Join(directory.Path, "private-record.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var operation = new RecordRunOperator(() => Store.Transport, Clock, Deadline);
        var root = new RootCommand { MetricCommandLine.Create(() => Store.Transport, Clock) };
        var metrics = (Command)root.Subcommands.Single(command => command.Name == "metrics");
        metrics.Subcommands.Remove(metrics.Subcommands.Single(command => command.Name == "record-run"));
        RecordRunCommandLine.Add(metrics, null, null, operation);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["metrics", "record-run", "--site", path, .. arguments]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain("metrics.example.test", StringComparison.Ordinal);
        transcript.ShouldNotContain("private store", StringComparison.Ordinal);
        return (exit, output.ToString().Length == 0 ? null : JsonNode.Parse(output.ToString())!.AsObject(), error.ToString());
    }

    /// <summary>Removes the temporary directory and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Store.Dispose();
    }
}
