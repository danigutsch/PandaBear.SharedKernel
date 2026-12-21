using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises reviewed bytes, encrypted snapshot custody and recipient verification without contacting a host.</summary>
public sealed class ServiceInputsTests
{
    [Fact]
    public async Task Refuses_ordinary_guest_activation_before_reading_any_retained_input()
    {
        // Arrange
        var peer = new RetainedSyncthingService("archive", "host", "/srv/native", "/srv/content", "/shared", "previous-device",
            "operator/config.xml", new string('A', 64), new("lan", 8384), "operator", "lan", 22000, []);
        var site = ServiceArtifactFixture.Site() with { Services = [peer] };

        // Act
        var result = await ServiceInputs.Read(site, "host", "absent", "absent.yaml", new string('B', 64), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.ErrorDetails!.Detail.ShouldContain("independently fenced activation", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reads_only_the_verified_scrape_files_into_the_guest_transfer(bool changed)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        const string config = "scrape_configs: []\n";
        const string discovery = "- targets: [example:8428]\n";
        var source = new MetricsScrapeFile("scrape.yml", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config))));
        var target = new MetricsScrapeFile("app.yml", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(discovery))));
        var scrape = new MetricsScrapeConfiguration(source, [target], []);
        var metric = new VictoriaMetricsService("metrics", "host", "/srv/site/metrics", 7) { Scrape = scrape };
        var site = ServiceArtifactFixture.Site() with { Services = [metric], Secrets = [] };
        var directory = MetricsScrapeFiles.PublishedDirectory(scrape);
        var compose = $$$"""
            services:
              metrics:
                image: docker.io/victoriametrics/victoria-metrics@sha256:f60dc268b54ecf87f6e09d740c2b732838aa9193090cc741417c9f6386a130df
                command: ['-storageDataPath=/victoria-metrics-data', '-retentionPeriod=7d', '-opentelemetry.usePrometheusNaming', '-promscrape.config=/etc/prometheus/scrape.yml', '-promscrape.configCheckInterval=1m', '-promscrape.fileSDCheckInterval=15s']
                expose: ['8428']
                volumes:
                  - {type: bind, target: /victoria-metrics-data, source: /srv/site/metrics, read_only: false}
                  - {type: bind, target: /etc/prometheus/scrape.yml, source: ./{{{directory}}}/scrape.yml, read_only: true}
                  - {type: bind, target: /etc/victoriametrics/targets, source: ./{{{directory}}}/targets, read_only: true}
                healthcheck: {test: [CMD, wget, -qO, /dev/null, 'http://127.0.0.1:8428/health'], interval: 30s, timeout: 5s, retries: 3, start_period: 0s}
                restart: unless-stopped
                stop_grace_period: 30s
                networks: [aspire]
            networks: {aspire: {driver: bridge}}
            """;
        await File.WriteAllTextAsync(Path.Join(root.Path, "compose.yaml"), compose, token);
        await File.WriteAllTextAsync(Path.Join(root.Path, source.Path), config, token);
        await File.WriteAllTextAsync(Path.Join(root.Path, target.Path), changed ? "[]\n" : discovery, token);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(compose)));

        // Act
        var result = await ServiceInputs.Read(site, "host", root.Path, "compose.yaml", digest, token);

        // Assert
        result.IsSuccess.ShouldBe(!changed);
        if (!changed)
        {
            using var inputs = result.Value;
            await File.WriteAllTextAsync(Path.Join(root.Path, target.Path), "[]\n", token);
            Encoding.UTF8.GetString(inputs.Assets[directory + "/targets/app.yml"]).ShouldBe(discovery);
            Encoding.UTF8.GetString(inputs.Assets[directory + "/scrape.yml"]).ShouldBe(config);
        }
    }

    [Theory]
    [InlineData("matched")]
    [InlineData("wrong-digest")]
    [InlineData("unsafe-path")]
    [InlineData("wrong-service")]
    [InlineData("bad-ciphertext")]
    [InlineData("missing-file")]
    public async Task Reading_inputs_revalidates_the_approved_bytes_and_exact_secret_recipients(string fault)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        var samples = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab");
        var read = await InventoryYamlReader.ReadFile(Path.Combine(samples, "site.yaml"), token);
        var owners = read.Value;
        var site = ServiceArtifactFixture.Site() with
        {
            RecipientGroups = owners.RecipientGroups,
            Secrets = [new InventorySecret("passwords.sops.yaml", owners.Secrets.ShouldHaveSingleItem().RecipientGroup)]
        };
        var original = Path.Combine(samples, "shared.sops.yaml");
        var cipher = Path.Combine(root.Path, "passwords.sops.yaml");
        if (fault == "bad-ciphertext")
        {
            await File.WriteAllTextAsync(cipher, "private-fixture-marker", token);
        }
        else if (fault != "missing-file")
        {
            File.Copy(original, cipher);
        }

        var bytes = Encoding.UTF8.GetBytes(fault == "wrong-service" ? "{}" : ServiceArtifactFixture.Compose);
        await File.WriteAllBytesAsync(Path.Combine(root.Path, "compose.yaml"), bytes, token);
        var digest = fault == "wrong-digest" ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(bytes));

        // Act
        var result = await ServiceInputs.Read(site, "host", root.Path, fault == "unsafe-path" ? "../compose.yaml" : "compose.yaml", digest, token);

        // Assert
        if (fault == "matched")
        {
            using var inputs = result.ShouldBeSuccess();
            inputs.Compose.ShouldBe(bytes);
            inputs.Credentials.Length.ShouldBe(64);
            var copy = await File.ReadAllBytesAsync(Path.Combine(inputs.SecretRoot, "passwords.sops.yaml"), token);
            copy.ShouldBe(await File.ReadAllBytesAsync(original, token));
        }
        else
        {
            result.IsFailure.ShouldBeTrue();
            result.ErrorDetails!.Detail.ShouldNotContain("private-fixture-marker", StringComparison.Ordinal);
        }
    }
}
