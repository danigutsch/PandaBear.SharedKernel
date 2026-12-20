using System.Security.Cryptography;
using System.Text;
using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Reads the site's checksum-qualified scrape period alongside bounded native Grafana boards.</summary>
public sealed class MetricDashboardFilesTests
{
    [Theory]
    [InlineData("500ms", "2s")]
    [InlineData("0.25s", "1s")]
    [InlineData("1.5m", "360s")]
    [InlineData("1h", "14400s")]
    [InlineData("10", "40s")]
    [InlineData("2d", null)]
    [InlineData("0s", null)]
    [InlineData("0.0001s", null)]
    [InlineData("abc", null)]
    [InlineData("99999999999999999h", null)]
    [InlineData("", null)]
    public async Task The_actual_scrape_file_supplies_the_rate_interval(string duration, string? expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(duration);
        using var root = new TemporaryDirectory();
        var directory = Directory.CreateDirectory(Path.Join(root.Path, "boards"));
        await File.WriteAllTextAsync(Path.Join(directory.FullName, "z.json"), """{"panels":[{"targets":[{"expr":"$__rate_interval"}]}]}""", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(directory.FullName, "a.json"), "{}", TestContext.Current.CancellationToken);
        var config = Encoding.UTF8.GetBytes(duration.Length == 0 ? "{}" : $"global: {{scrape_interval: '{duration}'}}");
        await File.WriteAllBytesAsync(Path.Join(root.Path, "scrape.yml"), config, TestContext.Current.CancellationToken);
        var source = new MetricDashboardSource("boards", "24h", [], []);
        var scrape = new MetricsScrapeFile("scrape.yml", Convert.ToHexString(SHA256.HashData(config)));

        // Act
        var result = await MetricDashboardFiles.Read(root.Path, source, scrape, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(expected is not null);
        if (expected is not null)
        {
            result.Value.Keys.ShouldBe(["a.json", "z.json"]);
            result.Value["z.json"].Queries.ShouldHaveSingleItem().Resolved.ShouldBe(expected);
        }
    }

    [Theory]
    [InlineData("empty", true)]
    [InlineData("unrelated", true)]
    [InlineData("digest", false)]
    [InlineData("missing", false)]
    [InlineData("bad-board", false)]
    [InlineData("large-board", false)]
    [InlineData("many-boards", false)]
    [InlineData("aggregate", false)]
    public async Task A_reviewed_source_must_be_readable_and_fit_the_per_file_and_aggregate_limits(string issue, bool ok)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var directory = Directory.CreateDirectory(Path.Join(root.Path, "boards"));
        var config = "global: {scrape_interval: 30s}"u8.ToArray();
        await File.WriteAllBytesAsync(Path.Join(root.Path, "scrape.yml"), config, TestContext.Current.CancellationToken);
        var scrape = new MetricsScrapeFile("scrape.yml", issue == "digest" ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(config)));
        var source = new MetricDashboardSource(issue == "missing" ? "missing" : "boards", "24h", [], []);
        if (issue is "bad-board" or "unrelated" or "large-board")
        {
            await File.WriteAllTextAsync(Path.Join(directory.FullName, issue == "unrelated" ? "ignored.txt" : "one.json"),
                issue == "large-board" ? new string('x', 1024 * 1024 + 1) : "{", TestContext.Current.CancellationToken);
        }
        else if (issue is "many-boards" or "aggregate")
        {
            var content = issue == "aggregate" ? "{}".PadRight(1024 * 1024) : "{}";
            var count = issue == "aggregate" ? 17 : 257;
            for (var index = 0; index < count; index++)
            {
                await File.WriteAllTextAsync(Path.Join(directory.FullName, FormattableString.Invariant($"{index}.json")), content, TestContext.Current.CancellationToken);
            }
        }

        // Act
        var result = await MetricDashboardFiles.Read(root.Path, source, scrape, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(ok);
        if (ok)
        {
            result.Value.ShouldBeEmpty();
        }
    }
}
