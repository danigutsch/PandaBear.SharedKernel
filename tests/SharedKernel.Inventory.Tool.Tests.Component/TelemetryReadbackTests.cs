using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Results;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks published and private service protocols without executing programs in shell-free telemetry images.</summary>
public sealed class TelemetryReadbackTests
{
    private const string Vector = """{"status":"success","data":{"resultType":"vector","result":[{"value":[1700000000,"1"]}]}}""";

    [Theory]
    [InlineData(true, "OK", Vector, "92", true)]
    [InlineData(true, "OK", "{}", "92", false)]
    [InlineData(true, "OK", """{"status":"error","data":{"resultType":"vector","result":[]}}""", "92", false)]
    [InlineData(true, "OK", """{"status":"success","data":{"resultType":"scalar","result":[]}}""", "92", false)]
    [InlineData(true, "OK", """{"status":"success","data":{"resultType":"vector","result":[]}}""", "92", false)]
    [InlineData(true, "OK", """{"status":"success","data":{"resultType":"vector","result":[{"value":[0,"1"]}]}}""", "92", false)]
    [InlineData(true, "OK", "invalid", "92", false)]
    [InlineData(true, "OK", Vector, "93", false)]
    [InlineData(false, "OK", "401", "92", true)]
    [InlineData(false, "", "401", "92", false)]
    [InlineData(false, "OK", "200", "92", false)]
    public async Task Private_readback_validates_application_content_and_rechecks_the_container_namespace(bool metrics, string health, string query, string lastPid, bool valid)
    {
        // Arrange
        var host = ServiceArtifactFixture.Site().Hosts[0];
        InventoryService service = metrics ? new VictoriaMetricsService("metrics", "site", "/data", 10)
            : new VictoriaLogsService("journal", "site", "/data", 10, 1_000_000_000, "reader", new("logs-password", "site.sops.yaml#password"));
        var inspected = false;
        var observer = ScriptedProcessRunner.Answering(run =>
        {
            if (run.FileName == "/usr/bin/docker")
            {
                var response = inspected ? lastPid : "92";
                inspected = true;
                return new ProcessOutput(0, response);
            }

            return new ProcessOutput(0, run.Arguments[^1].EndsWith("/health", StringComparison.Ordinal) ? health : query);
        });

        // Act
        var result = await TelemetryReadback.Check(observer, host, service, "0123456789ab", TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(valid);
        observer.Runs.ShouldContain(run => run.FileName == "/usr/bin/nsenter" && run.Arguments.Contains("--net"));
        observer.Runs.ShouldNotContain(run => run.Arguments.Contains("exec"));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Explicit_apply_sends_the_protected_query_credential_only_on_stdin_and_clears_the_frame(bool accepts, bool success)
    {
        // Arrange
        var host = ServiceArtifactFixture.Site().Hosts[0];
        var service = new VictoriaLogsService("journal", "site", "/data", 10, 1_000_000_000, "reader", new("logs-password", "site.sops.yaml#password"));
        var observer = ScriptedProcessRunner.Answering(_ => new ProcessOutput(0, "93"));
        var retained = Array.Empty<byte>();
        var ct = TestContext.Current.CancellationToken;

        // Act
        var opened = await ServicePasswords.Read([service], (_, _) => Task.FromResult(Result.Ok(SecretBytes.CopyOf("separate-test-value"u8))), ct);

        // Assert
        using var passwords = opened.ShouldBeSuccess();
        var guest = new ServiceGuest(observer, (command, bytes, _) =>
        {
            retained = bytes;
            command.FileName.ShouldBe("/usr/bin/nsenter");
            command.ArgumentList.ShouldContain("--config");
            command.ArgumentList.Any(arg => arg.Contains("separate-test-value", StringComparison.Ordinal)).ShouldBeFalse();
            var expected = Convert.ToBase64String("reader:separate-test-value"u8);
            Encoding.ASCII.GetString(bytes).ShouldBe("header = \"Authorization: Basic " + expected + "\"\n");
            return Task.FromResult(accepts ? Result.Ok() : Result.Error("rejected"));
        });

        var result = await TelemetryReadback.Authenticate(guest, host, service, "0123456789ab", passwords, ct);

        result.ShouldBe(success);
        retained.All(value => value == 0).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, "1")]
    [InlineData(0, "stale")]
    [InlineData(1, "93")]
    public async Task Private_listener_refuses_an_unusable_container_pid_before_starting_any_query(int status, string pid)
    {
        // Arrange
        var host = ServiceArtifactFixture.Site().Hosts[0];
        var service = new VictoriaLogsService("journal", "site", "/data", 10, 1_000_000_000, "reader", new("logs-password", "site.sops.yaml#password"));
        var observer = ScriptedProcessRunner.Answering(_ => new ProcessOutput(status, pid));
        var guest = new ServiceGuest(observer, (_, _, _) => throw new InvalidOperationException("No authenticated query may be sent."));
        var token = TestContext.Current.CancellationToken;

        // Act
        var empty = await ServicePasswords.Read([], "missing-snapshot", "missing-identity", token);

        // Assert
        using var passwords = empty.ShouldBeSuccess();

        var anonymous = await TelemetryReadback.Check(observer, host, service, "0123456789ab", token);
        var authenticated = await TelemetryReadback.Authenticate(guest, host, service, "0123456789ab", passwords, token);

        anonymous.ShouldBeFalse();
        authenticated.ShouldBeFalse();
        observer.Runs.ShouldAllSatisfy(run => run.FileName.ShouldBe("/usr/bin/docker"));
    }

    [Fact]
    public async Task Published_readback_uses_the_declared_address_and_does_not_enter_a_container()
    {
        // Arrange
        var host = ServiceArtifactFixture.Site().Hosts[0];
        var service = new VictoriaMetricsService("metrics", "site", "/data", 10) { Http = new(host.Addresses[0].NetworkId, 8102) };
        var observer = ScriptedProcessRunner.Answering(run => new ProcessOutput(0, run.Arguments[^1].EndsWith("/health", StringComparison.Ordinal) ? "OK" : Vector));

        // Act
        var result = await TelemetryReadback.Check(observer, host, service, "0123456789ab", TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeTrue();
        observer.Runs.ShouldAllSatisfy(run => run.FileName.ShouldBe("/usr/bin/curl"));
        observer.Runs[1].Arguments[^1].ShouldContain(":8102/api/v1/query", StringComparison.Ordinal);
    }
}
