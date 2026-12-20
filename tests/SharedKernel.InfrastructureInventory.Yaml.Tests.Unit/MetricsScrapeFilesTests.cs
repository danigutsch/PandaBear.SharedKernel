using System.Security.Cryptography;
using System.Text;
using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Validates immutable native file inputs, independent credential bindings and bounded reads.</summary>
public sealed class MetricsScrapeFilesTests
{
    [Theory]
    [InlineData("username: '%{PUBLIC_USER}'", true)]
    [InlineData("password: '%{PUBLIC_USER}'", false)]
    [InlineData("username: 'prefix%{PUBLIC_USER}'", false)]
    [InlineData("credentials: '%{PUBLIC_USER}'", false)]
    [InlineData("bearer_token: '%{PUBLIC_USER}'", false)]
    public async Task Public_substitutions_may_only_supply_usernames(string authField, bool valid)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        var source = "scrape_configs:\n  - job_name: probe\n    basic_auth: {" + authField + "}\n";
        var path = Path.Join(root.Path, "scrape.yml");
        await File.WriteAllTextAsync(path, source, token);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
        var scrape = new MetricsScrapeConfiguration(new MetricsScrapeFile("scrape.yml", hash), [], [])
        {
            Usernames = new Dictionary<string, string>(StringComparer.Ordinal) { ["PUBLIC_USER"] = "reader" }
        };

        // Act
        var result = await MetricsScrapeFiles.Read(root.Path, scrape, token);

        // Assert
        result.IsSuccess.ShouldBe(valid);
    }

    [Theory]
    [InlineData("'%{API_KEY}'", true)]
    [InlineData("'%{UNKNOWN_KEY}'", false)]
    [InlineData("literal", false)]
    [InlineData("{}", false)]
    public async Task Maps_only_declared_authentication_substitutions(string credential, bool valid)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        var source = "scrape_configs:\n  - job_name: probe\n    authorization: {credentials: " + credential + "}\n# example %{COMMENT_ONLY}\n";
        var bytes = Encoding.UTF8.GetBytes(source);
        await File.WriteAllBytesAsync(Path.Join(root.Path, "scrape.yml"), bytes, token);
        var config = new MetricsScrapeConfiguration(new MetricsScrapeFile("scrape.yml", Convert.ToHexStringLower(SHA256.HashData(bytes))),
            [], [new MetricsScrapeCredential("API_KEY", new ServicePassword("probe-key", "example.sops.yaml#token"))]);

        // Act
        var result = await MetricsScrapeFiles.Read(root.Path, config, token);

        // Assert
        result.IsSuccess.ShouldBe(valid);
        if (valid)
        {
            result.Value["/etc/prometheus/scrape.yml"].ShouldContain("%{SITE_SCRAPE_PROBE_KEY}", StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("config", "[]")]
    [InlineData("target", "not-a-sequence")]
    [InlineData("digest", "[]")]
    [InlineData("path", "[]")]
    public async Task Rejects_wrong_shapes_paths_and_digests(string fault, string text)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        var config = Encoding.UTF8.GetBytes(fault == "config" ? text : "scrape_configs: []");
        var target = Encoding.UTF8.GetBytes(text);
        await File.WriteAllBytesAsync(Path.Join(root.Path, "scrape.yml"), config, token);
        await File.WriteAllBytesAsync(Path.Join(root.Path, "targets.yml"), target, token);
        var files = new MetricsScrapeConfiguration(new MetricsScrapeFile("scrape.yml", Convert.ToHexStringLower(SHA256.HashData(config))),
            [new MetricsScrapeFile(fault == "path" ? "../targets.yml" : "targets.yml", fault == "digest" ? new string('a', 64) : Convert.ToHexStringLower(SHA256.HashData(target)))], []);

        // Act
        var result = await MetricsScrapeFiles.Read(root.Path, files, token);

        // Assert
        result.IsFailure.ShouldBeTrue();
    }
}
