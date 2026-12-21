using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the inventory command with distinct real-world archive cadences and sources.</summary>
public sealed class ArchiveVerificationTests
{
    private static readonly string Site = Path.Join(AppContext.BaseDirectory, "Sites", "archives", "site.yaml");
    private const string Empty = """{"resultType":"vector","result":[]}""";

    [Theory]
    [InlineData("7", "30", "2", "-1", 0, "7 archived items")]
    [InlineData("+Inf", "30", "2", "-1", 2, "finite")]
    [InlineData("-3", "30", "2", "-1", 2, "invalid archive age or item count")]
    [InlineData("2.5", "30", "2", "-1", 2, "invalid archive age or item count")]
    [InlineData("7", "-1", "2", "-1", 2, "invalid archive age or item count")]
    [InlineData("7", "3888000", "2", null, 0, "OK monthly")]
    [InlineData("7", "60", null, null, 1, "holds no items")]
    [InlineData("0", "30", "2", "-1", 1, "holds no items")]
    [InlineData("7", "3888001", "2", "-1", 1, "stale")]
    [InlineData("7", "30", "2", "1", 1, "never finished")]
    [InlineData("7", null, "2", null, 1, "no completion timestamp")]
    [InlineData("7", null, null, null, 1, "no successful archive")]
    public async Task Required_sources_are_read_through_their_own_windows(string count, string? age,
        string? monthlyCount, string? unfinished, int expected, string message)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        foreach (var data in new[] { MetricInspectionFixture.ArchiveRow("60", "invoices"), MetricInspectionFixture.ArchiveRow(count, "invoices"), MetricInspectionFixture.ArchiveRow(age), MetricInspectionFixture.ArchiveRow(monthlyCount), MetricInspectionFixture.ArchiveRow(unfinished) })
        {
            native.Enqueue(MetricInspectionFixture.Reply(data));
        }

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["archives"], Site);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        var diagnostic = result.Output + result.Error;
        diagnostic.ShouldContain(message, StringComparison.Ordinal);
        native.Requests.Select(request => request.PathAndQuery.Split("&step=", StringSplitOptions.None)[1])
            .ShouldBe(["48h", "48h", "1080h", "1080h", "1080h"]);
    }

    [Theory]
    [InlineData(true, 503, 2, "UNPROVEN")]
    [InlineData(false, 422, 1, "HTTP 422")]
    public async Task Store_and_query_failures_do_not_hide_a_separate_producer(bool ageRefused, int status, int exit, string message)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        foreach (var response in new[]
        {
            ageRefused ? new HttpResponseMessage((HttpStatusCode)status) : MetricInspectionFixture.Reply(MetricInspectionFixture.ArchiveRow("45", "invoices")),
            ageRefused ? MetricInspectionFixture.Reply(MetricInspectionFixture.ArchiveRow("6", "invoices")) : new HttpResponseMessage((HttpStatusCode)status),
            MetricInspectionFixture.Reply(MetricInspectionFixture.ArchiveRow("40")), MetricInspectionFixture.Reply(MetricInspectionFixture.ArchiveRow("3")), MetricInspectionFixture.Reply(Empty)
        })
        {
            native.Enqueue(response);
        }

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["archives"], Site);

        // Assert
        result.ExitCode.ShouldBe(exit);
        result.Error.ShouldContain(message, StringComparison.Ordinal);
        result.Output.ShouldContain("OK monthly: 3 archived items", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("false", "[]", 0)]
    [InlineData("ambiguous", "[]", 2)]
    [InlineData("false", "none", 2)]
    [InlineData("false", "[{id: a, active: true}, {id: a, active: false}]", 2)]
    [InlineData("false", "[{id: a, active: sometimes}]", 2)]
    [InlineData("false", "[{active: true}]", 2)]
    public async Task Missing_or_ambiguous_membership_never_uses_an_undeclared_archive(
        string monthly, string archives, int expected)
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Join(folder.Path, "sources.yaml"), $"archives: {archives}\nmonthly_export: {monthly}\n",
            TestContext.Current.CancellationToken);
        using var native = new TestHttpMessageHandler();

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["archives", "--root", folder.Path], Site);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        var diagnostic = result.Output + result.Error;
        diagnostic.ShouldContain(expected == 0 ? "SKIP nightly" : "roster", StringComparison.Ordinal);
        native.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_absent_site_roster_is_an_actionable_configuration_failure()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var native = new TestHttpMessageHandler();

        // Act
        var unknown = await MetricInspectionFixture.Invoke(native, ["archives"]);

        // Assert
        unknown.ExitCode.ShouldBe(2);
        unknown.Error.ShouldContain("declare at least one archive", StringComparison.Ordinal);
        var absent = await MetricInspectionFixture.Invoke(native, ["archives", "--root", folder.Path], Site);
        absent.ExitCode.ShouldBe(2);
        absent.Error.ShouldContain("roster", StringComparison.Ordinal);
        native.Requests.ShouldBeEmpty();
    }


    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task Disabled_producers_do_not_require_a_metrics_listener(bool enabled, int expected)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var site = Path.Join(root.Path, "site.yaml");
        var text = await File.ReadAllTextAsync(Site, TestContext.Current.CancellationToken);
        var lines = text.Split('\n').Where(line => !line.Contains("httpNetwork:", StringComparison.Ordinal) && !line.Contains("httpPort:", StringComparison.Ordinal));
        await File.WriteAllTextAsync(site, string.Join('\n', lines), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(root.Path, "sources.yaml"), $"archives: []\nmonthly_export: {enabled}\n", TestContext.Current.CancellationToken);
        using var native = new TestHttpMessageHandler();

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["archives"], site);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        native.Requests.ShouldBeEmpty();
    }
}
