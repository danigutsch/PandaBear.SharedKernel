using System.Text;

namespace SharedKernel.VictoriaMetrics.Tests.Unit;

/// <summary>Checks provisioned dashboard targets, per-board time macros and exact variable identity.</summary>
public sealed class GrafanaMetricDashboardTests
{
    [Fact]
    public void The_dashboard_window_scraper_and_declared_variables_resolve_at_token_boundaries()
    {
        // Arrange
        const string board = """
            {"time":{"from":"now-7d"},"templating":{"list":[
                {"name":"station","current":{"value":["east","west"]}},
                {"name":"metric","current":{"value":"depth"}},
                {"name":"count","current":{"value":3}},{"name":"enabled","current":{"value":true}},
                {"name":"skipped","current":{"value":null}},{"name":"absent"}]},
             "panels":[{"panels":[{"panels":[{"title":"Supply","targets":[{},{"expr":"$metric ${station} $__range $__rate_interval $count $enabled $metric_extra $metric_extra ${missing}"}]}]}]}]}
            """;

        // Act
        var parsed = GrafanaMetricDashboard.Read(Encoding.UTF8.GetBytes(board), "24h", TimeSpan.FromMilliseconds(125)).ShouldBeSuccess();

        // Assert
        parsed.Window.ShouldBe("7d");
        var query = parsed.Queries.ShouldHaveSingleItem();
        query.Title.ShouldBe("Supply");
        query.Expression.ShouldStartWith("$metric", StringComparison.Ordinal);
        query.Resolved.ShouldBe("depth east|west 7d 500ms 3 true $metric_extra $metric_extra ${missing}");
        query.Unresolved.ShouldBe(["$metric_extra", "${missing}"]);
    }

    [Theory]
    [InlineData("""{"panels":[{"targets":[{"expr":"$__range $__rate_interval"}]}]}""", true)]
    [InlineData("""{"time":{"from":"2026-01-01"},"panels":[{"title":null,"targets":[{"expr":"$__range $__rate_interval"}]}]}""", true)]
    [InlineData("""{"time":{"from":"now-0s"},"templating":{},"panels":[{"targets":[{"expr":"$__range $__rate_interval"}]}]}""", true)]
    [InlineData("""{"panels":[{"title":"Description"}]}""", false)]
    public void Absolute_and_omitted_pickers_use_the_declared_fallback(string board, bool target)
    {
        // Act
        var parsed = GrafanaMetricDashboard.Read(Encoding.UTF8.GetBytes(board), "30d", TimeSpan.FromSeconds(15)).ShouldBeSuccess();

        // Assert
        parsed.Window.ShouldBe("30d");
        parsed.Queries.Count.ShouldBe(target ? 1 : 0);
        if (target)
        {
            parsed.Queries[0].Title.ShouldBe("(untitled)");
            parsed.Queries[0].Resolved.ShouldBe("30d 60s");
        }
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("""{"panels":[],"panels":[]}""")]
    [InlineData("""{"templating":{"list":[{"current":{"value":"x"}}]}}""")]
    [InlineData("""{"templating":{"list":[{"name":null,"current":{"value":1}}]}}""")]
    [InlineData("""{"templating":{"list":[{"name":"test","current":{"value":{}}}]}}""")]
    [InlineData("""{"templating":{"list":[{"name":"a","current":{"value":1}},{"name":"a","current":{"value":2}}]}}""")]
    [InlineData("""{"panels":[{"targets":[{"expr":null}]}]}""")]
    [InlineData("""{"panels":{}}""")]
    public void Malformed_files_do_not_prove_a_dashboard(string board)
    {
        // Act, Assert
        GrafanaMetricDashboard.Read(Encoding.UTF8.GetBytes(board), "1h", TimeSpan.FromMinutes(1)).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("0s", 10000)]
    [InlineData("15", 10000)]
    [InlineData("delay", 10000)]
    [InlineData("1d", 0)]
    [InlineData("1d", 15)]
    public void Invalid_site_windows_or_submillisecond_rates_cannot_be_applied(string window, long ticks)
    {
        // Act, Assert
        GrafanaMetricDashboard.Read("{}"u8.ToArray(), window, TimeSpan.FromTicks(ticks)).IsFailure.ShouldBeTrue();
    }
}
