using System.Security.Cryptography;
using System.Text;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Exercises the installed publisher's native scrape configuration and its reviewed site-relative inputs.</summary>
public sealed class TelemetryScrapeTests
{
    private const string Config = """
        scrape_configs:
          - job_name: journal
            basic_auth:
              username: '%{EXPORTER_USER}'
              password: '%{EXPORTER_TOKEN}'
            file_sd_configs:
              - files: [/etc/victoriametrics/targets/*.yml]
        """;
    private const string Targets = "- targets: [journal:9428]\n";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Publishes_only_verified_site_files_and_native_credential_references(bool changeTarget)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        var site = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml"), token);
        var configHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Config)));
        var targetHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Targets)));
        var declaration = $$"""
                scrape:
                  config: {path: scrape.yml, sha256: {{configHash}}}
                  targets: [{path: sources.yml, sha256: {{targetHash}}}]
                  usernames: {EXPORTER_USER: log-writer}
                  credentials: [{variable: EXPORTER_TOKEN, parameter: probe-token, secret: telemetry.sops.yaml#journal}]
                httpNetwork: transport
            """;
        var file = Path.Join(root.Path, "site.yaml");
        var output = Path.Join(root.Path, "generated");
        await File.WriteAllTextAsync(file, site.Replace("    httpNetwork: transport", declaration, StringComparison.Ordinal), token);
        await File.WriteAllTextAsync(Path.Join(root.Path, "scrape.yml"), Config, token);
        await File.WriteAllTextAsync(Path.Join(root.Path, "sources.yml"), changeTarget ? "[]\n" : Targets, token);

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output, "--site", file, "--site-host", "lab-opal"]);

        // Assert
        exit.ShouldBe(changeTarget ? 1 : 0);
        if (!changeTarget)
        {
            var yaml = await File.ReadAllTextAsync(Path.Join(output, "docker-compose.yaml"), token);
            yaml.ShouldContain("/etc/prometheus/scrape.yml", StringComparison.Ordinal);
            yaml.ShouldContain("/etc/victoriametrics/targets", StringComparison.Ordinal);
            yaml.Split("read_only: true", StringSplitOptions.None).Length.ShouldBe(3);
            var published = Directory.GetDirectories(Path.Join(output, "site-config")).ShouldHaveSingleItem();
            var config = await File.ReadAllTextAsync(Path.Join(published, "scrape.yml"), token);
            config.ShouldContain("%{SITE_SCRAPE_PROBE_TOKEN}", StringComparison.Ordinal);
            config.ShouldContain("%{SITE_USERNAME_EXPORTER_USER}", StringComparison.Ordinal);
            yaml.ShouldContain("SITE_USERNAME_EXPORTER_USER:", StringComparison.Ordinal);
            var parsed = await InventoryYamlReader.ReadFile(file, token);
            InventoryComposeInspector.Images(parsed.ShouldBeSuccess(), "lab-opal", yaml).IsSuccess.ShouldBeTrue();
            var publishedTargets = await File.ReadAllTextAsync(Path.Join(published, "targets", "sources.yml"), token);
            publishedTargets.ShouldBe(Targets);
            yaml.ShouldContain("${PROBE_TOKEN}", StringComparison.Ordinal);
        }
    }
}
