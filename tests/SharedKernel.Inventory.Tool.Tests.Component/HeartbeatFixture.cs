using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>monitoring heartbeat</c> against a fake Gatus with a fixed clock and rejects any transcript that discloses the token.</summary>
internal sealed class HeartbeatFixture : IDisposable
{
    /// <summary>The moment the clock reports.</summary>
    internal static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    /// <summary>A synthetic declaration with two services.</summary>
    internal const string Declaration = """
        version: 1
        endpoint: https://status.example.test
        tokenRef: HEARTBEAT_TEST_TOKEN
        services: [vaultwarden, authentik]
        group: recovery
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the fake server.</summary>
    internal FakeGatus Server { get; } = new();

    /// <summary>Gets or sets the deadline of a request.</summary>
    internal TimeSpan? Deadline { get; set; }

    /// <summary>Runs one command and returns the exit code, parsed report and both streams.</summary>
    /// <param name="service">The reporting service.</param>
    /// <param name="result"><c>success</c>, <c>failure</c> or <see langword="null"/> for the controller heartbeat.</param>
    /// <param name="token">The token the environment holds.</param>
    /// <param name="declaration">The declaration text.</param>
    internal async Task<(int Exit, JsonObject? Report, string Error)> Run(string service = "vaultwarden", string? result = null, string? token = FakeGatus.Token, string declaration = Declaration)
    {
        var path = Path.Join(directory.Path, "private-heartbeat.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var operation = new HeartbeatOperator(() => Server.Transport, _ => token, new FixedTimeProvider(Now), Deadline);
        var root = new RootCommand { MonitoringCommandLine.Create(null, operation) };
        List<string> args = ["monitoring", "heartbeat", "--site", path, "--service", service];
        if (result is not null)
        {
            args.AddRange(["--result", result]);
        }

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse([.. args]).InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeGatus.Token, "wrong-token", "private-heartbeat" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (exit, output.ToString().StartsWith('{', StringComparison.Ordinal) ? JsonNode.Parse(output.ToString())!.AsObject() : null, error.ToString());
    }

    /// <summary>Removes the temporary declaration and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Server.Dispose();
    }
}
