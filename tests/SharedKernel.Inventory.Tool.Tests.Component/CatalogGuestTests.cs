using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.InfrastructureInventory.Yaml.Tests;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.Secrets;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Qualifies guest paths, published visibility and native telemetry readback against site declarations.</summary>
public sealed class CatalogGuestTests
{
    private static VictoriaMetricsService Metrics => new("metrics", "site", "/srv/site/metrics", 30);
    private static VictoriaLogsService Logs => new("logs", "site", "/srv/site/logs", 14, 1_000_000_000, "readback", new("logs-password", "site.sops.yaml#password"));

    [Fact]
    public void Distinguishes_metrics_and_journal_storage_claims_from_database_and_forge_storage()
    {
        var layout = ServiceGuest.Layout([Metrics, Logs]);

        layout.ShouldBe(["metrics", "victoria-metrics", "/srv/site/metrics", "-", "logs", "victoria-logs", "/srv/site/logs", "-"]);
    }

    [Fact]
    public async Task Service_apply_transfers_the_exact_configuration_and_discovery_bytes_with_the_approved_compose_file()
    {
        var host = ServiceArtifactFixture.Site().Hosts[0];
        var scrape = new MetricsScrapeConfiguration(new("scrape.yml", new string('a', 64)), [new("hosts.yml", new string('b', 64))], []);
        var service = Metrics with { Scrape = scrape };
        var directory = MetricsScrapeFiles.PublishedDirectory(scrape);
        var assets = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [directory + "/targets/hosts.yml"] = "[{targets: []}]"u8.ToArray(),
            [directory + "/scrape.yml"] = "scrape_configs: []"u8.ToArray(),
        };
        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), "reviewed-yaml"u8.ToArray(), "digest",
            new Dictionary<string, string>(StringComparer.Ordinal) { [service.Id] = "metrics-image" }, "credentials", assets);
        var observer = ScriptedProcessRunner.Answering(run => new ProcessOutput(0, run.Arguments.Contains("observe") ? "-\n-" :
            run.Arguments.Contains("observe-assets") ? "missing" : ""));
        string? frame = null;
        var guest = new ServiceGuest(observer, (_, bytes, _) =>
        {
            frame = Encoding.UTF8.GetString(bytes);
            return Task.FromResult(Result.Error("stop after receiving native transport"));
        });
        using var report = new InvariantStringWriter();

        await new ServiceDeployment(host, [service], guest, inputs).Run("apply", (_, token) => ServicePasswords.Read([], (_, _) =>
            throw new InvalidOperationException("No secrets were declared."), token), report, TestContext.Current.CancellationToken);

        frame.ShouldBe("reviewed-yamlscrape_configs: [][{targets: []}]");
    }

    [Theory]
    [InlineData("apply", false, false)]
    [InlineData("apply", true, true)]
    [InlineData("verify", false, true)]
    [InlineData("plan", false, true)]
    public async Task Converged_journal_rechecks_the_protected_query_on_every_explicit_apply(string verb, bool credentialAccepted, bool success)
    {
        var host = ServiceArtifactFixture.Site().Hosts[0];
        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), "reviewed-yaml"u8.ToArray(), "digest",
            new Dictionary<string, string>(StringComparer.Ordinal) { [Logs.Id] = "logs-image" }, "credentials");
        var observer = ScriptedProcessRunner.Answering(run => new ProcessOutput(0, run.Arguments switch
        {
            _ when run.Arguments.Contains("observe") => "digest\ncredentials",
            ["ps", ..] => "0123456789ab|logs",
            ["image", ..] => "logs-sha",
            ["inspect", "--format", "{{.State.Pid}}", ..] => "93",
            ["inspect", "--format", var properties, ..] when properties.Contains(".State.Status", StringComparison.Ordinal) => "logs-image|logs-sha|running||unless-stopped",
            ["inspect", ..] => """[{"Type":"bind","RW":true,"Destination":"/victoria-logs-data","Source":"/srv/site/logs"}]""" + "\nnull",
            _ when run.Arguments[^1].EndsWith("/health", StringComparison.Ordinal) => "OK",
            _ => "401",
        }));
        var authenticated = 0;
        var guest = new ServiceGuest(observer, (command, _, _) =>
        {
            command.FileName.ShouldBe("/usr/bin/nsenter");
            command.ArgumentList.ShouldContain("--config");
            authenticated++;
            return Task.FromResult(credentialAccepted ? Result.Ok() : Result.Error("rejected"));
        });
        using var report = new InvariantStringWriter();
        var result = await new ServiceDeployment(host, [Logs], guest, inputs).Run(verb, (services, ct) =>
            ServicePasswords.Read(services, (_, _) => Task.FromResult(Result.Ok(SecretBytes.CopyOf("test-password"u8))), ct), report, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBe(success);
        report.ToString().ShouldBeEmpty();
        authenticated.ShouldBe(verb == "apply" ? 1 : 0);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public async Task Metrics_requires_the_declared_read_only_scrape_files_and_writable_storage(bool correctDirectory, bool writableConfig, bool accepted)
    {
        var host = ServiceArtifactFixture.Site().Hosts[0];
        var scrape = new MetricsScrapeConfiguration(new("scrape.yml", new string('a', 64)), [], []);
        var service = Metrics with { Scrape = scrape };
        var directory = host.Management!.StateRoot + "/" + (correctDirectory ? MetricsScrapeFiles.PublishedDirectory(scrape) : "substitute");
        var json = $$"""
            [{"Type":"bind","RW":true,"Destination":"/victoria-metrics-data","Source":"/srv/site/metrics"},
            {"Type":"bind","RW":{{(writableConfig ? "true" : "false")}},"Destination":"/etc/prometheus/scrape.yml","Source":"{{directory}}/scrape.yml"},
            {"Type":"bind","RW":false,"Destination":"/etc/victoriametrics/targets","Source":"{{directory}}/targets"}]
            """.Replace("\n", "", StringComparison.Ordinal);
        var observer = ScriptedProcessRunner.Answering(_ => new ProcessOutput(0, json + "\n{}"));

        var matches = await ServiceRuntime.Matches(observer, host, service, "0123456789ab", TestContext.Current.CancellationToken);

        matches.ShouldBe(accepted);
    }

    [Fact]
    public async Task Logs_with_a_private_listener_accepts_only_its_single_writable_storage_mount()
    {
        var host = ServiceArtifactFixture.Site().Hosts[0];
        var observer = ScriptedProcessRunner.Answering(_ => new ProcessOutput(0, """[{"Type":"bind","RW":true,"Destination":"/victoria-logs-data","Source":"/srv/site/logs"}]""" + "\nnull"));

        var matches = await ServiceRuntime.Matches(observer, host, Logs, "0123456789ab", TestContext.Current.CancellationToken);

        matches.ShouldBeTrue();
    }
}
