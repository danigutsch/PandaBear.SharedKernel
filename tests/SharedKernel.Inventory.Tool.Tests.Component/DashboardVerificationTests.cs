using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Verifies the complete provisioned dashboard operator flow through its native query transport.</summary>
public sealed class DashboardVerificationTests
{
    private static readonly string Site = Path.Join(AppContext.BaseDirectory, "Sites", "dashboards", "site.yaml");
    private const string Data = """{"resultType":"vector","result":[{"metric":{"station":"west"},"value":[12,"7"]}]}""";
    private const string Empty = """{"resultType":"vector","result":[]}""";

    [Theory]
    [InlineData(true, false, false, 0, "1 of 3")]
    [InlineData(true, false, true, 0, "2 of 3")]
    [InlineData(false, false, false, 1, "draws nothing")]
    [InlineData(true, true, false, 1, "STALE-ALLOWLIST")]
    public async Task Configured_panels_are_observed_with_their_own_window_and_distinct_empty_policies(
        bool required, bool temporary, bool quiet, int exit, string expected)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        foreach (var full in new[] { required, temporary, quiet })
        {
            native.Enqueue(MetricInspectionFixture.Reply(full ? Data : Empty));
        }

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["dashboards"], Site);

        // Assert
        result.ExitCode.ShouldBe(exit, result.Error);
        var diagnostic = result.Output + result.Error;
        diagnostic.ShouldContain(expected, StringComparison.Ordinal);
        native.Requests.Select(x => Uri.UnescapeDataString(x.PathAndQuery)).ShouldBe([
            "/api/v1/query?query=max_over_time(workshop_queue{station=\"west\"}[7d])&step=7d",
            "/api/v1/query?query=workshop_deliveries_total&step=7d",
            "/api/v1/query?query=workshop_active_alarms&step=7d"
        ]);
    }

    [Fact]
    public async Task A_native_scalar_read_is_observed_as_a_populated_target()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply("""{"resultType":"scalar","result":[12,"7"]}"""));
        native.Enqueue(MetricInspectionFixture.Reply(Empty));
        native.Enqueue(MetricInspectionFixture.Reply(Empty));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["dashboards"], Site);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("1 of 3", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(422, 1, "HTTP 422", 3)]
    [InlineData(503, 2, "UNPROVEN", 1)]
    public async Task A_refused_query_allows_remaining_targets_to_be_checked_and_an_unavailable_store_stops_the_run(int code, int exit, string message, int count)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(new HttpResponseMessage((HttpStatusCode)code));
        native.Enqueue(MetricInspectionFixture.Reply(Empty));
        native.Enqueue(MetricInspectionFixture.Reply(Empty));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["dashboards"], Site);

        // Assert
        result.ExitCode.ShouldBe(exit);
        result.Error.ShouldContain(message, StringComparison.Ordinal);
        native.Requests.Count.ShouldBe(count);
    }

    [Theory]
    [InlineData("""{"resultType":"scalar","result":[]}""")]
    [InlineData("""{"resultType":"matrix","result":[]}""")]
    [InlineData("""{"resultType":null,"result":[]}""")]
    [InlineData("""{"result":[{}]}""")]
    [InlineData("""{"result":[null]}""")]
    [InlineData("""{"result":[{"metric":0}]}""")]
    [InlineData("""{"result":[{"metric":{}}]}""")]
    [InlineData("""{"result":[{"metric":{},"value":null}]}""")]
    [InlineData("""{"result":[{"metric":{},"value":[0]}]}""")]
    [InlineData("""{"result":[{"metric":{},"value":["0","1"]}]}""")]
    [InlineData("""{"result":[{"metric":{},"value":[0,1]}]}""")]
    [InlineData("""{"result":{}}""")]
    [InlineData("{}")]
    public async Task Unexpected_instant_results_never_prove_a_panel(string data)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MetricInspectionFixture.Reply(data));

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["dashboards"], Site);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("UNPROVEN", StringComparison.Ordinal);
        native.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(null, "no dashboard JSON", 1)]
    [InlineData("{}", "no panel expression", 1)]
    [InlineData("""{"panels":[{"title":"Missing","targets":[{"expr":"$unset"}]}]}""", "UNRESOLVED $unset", 1)]
    [InlineData("{", "invalid JSON", 2)]
    public async Task Missing_or_unresolved_targets_and_orphaned_exceptions_are_actionable(string? board, string diagnostic, int exit)
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Join(folder.Path, "boards"));
        File.Copy(Path.Join(Path.GetDirectoryName(Site), "scrape.yml"), Path.Join(folder.Path, "scrape.yml"));
        if (board is not null)
        {
            await File.WriteAllTextAsync(Path.Join(folder.Path, "boards", "other.json"), board, TestContext.Current.CancellationToken);
        }

        using var native = new TestHttpMessageHandler();

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["dashboards", "--root", folder.Path], Site);

        // Assert
        result.ExitCode.ShouldBe(exit);
        result.Error.ShouldContain(diagnostic, StringComparison.Ordinal);
        if (board != "{")
        {
            result.Error.ShouldContain("STALE-ALLOWLIST", StringComparison.Ordinal);
            result.Error.ShouldContain("STALE-QUIET", StringComparison.Ordinal);
        }
        native.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_operator_requires_the_selected_store_to_declare_its_dashboard_source()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();

        // Act
        var result = await MetricInspectionFixture.Invoke(native, ["dashboards"]);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("Declare the provisioned dashboard", StringComparison.Ordinal);
        native.Requests.ShouldBeEmpty();
    }
}
