using System.Text.Json;
using SharedKernel.Testing;

namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Tests the <c>grafana check</c> and <c>grafana verify</c> commands with a fictional venue dashboard.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.CommandLineCapability)]
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class GrafanaCommandLineTests
{
    [Fact]
    public void Check_passes_for_dashboards_that_follow_the_contract()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteFile("dashboards/venue-rooms.json", VenueDashboard.Json);

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["grafana", "check", "--dashboards", "dashboards"]);

        // Assert
        run.ExitCode.ShouldBe(0);
        run.Output.ShouldContain("1 dashboard(s) follow the contract.", StringComparison.Ordinal);
    }

    [Fact]
    public void Check_lists_violations_and_fails()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteFile("dashboards/venue-doors.json", VenueDashboard.Json);

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["grafana", "check", "--dashboards", "dashboards"]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("- venue-doors: uid differs from the file name", StringComparison.Ordinal);
    }

    [Fact]
    public void Check_fails_with_a_usage_error_when_no_dashboard_file_exists()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteFile("dashboards/readme.txt", "none");

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["grafana", "check", "--dashboards", "dashboards"]);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldContain("No dashboard files were found.", StringComparison.Ordinal);
    }

    [Fact]
    public void Check_reports_a_file_that_is_not_JSON()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteFile("dashboards/broken.json", "{");

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["grafana", "check", "--dashboards", "dashboards"]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("Dashboard check failed:", StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_rejects_an_address_that_is_not_absolute()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["grafana", "verify", "--url", "not a url"]);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldContain("--url must be an absolute http or https address.", StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_rejects_an_address_with_another_scheme()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["grafana", "verify", "--url", "ftp://grafana.example"]);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldContain("--url must be an absolute http or https address.", StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_reports_a_grafana_that_cannot_be_reached_after_reading_the_checked_in_dashboards()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteFile("dashboards/venue-rooms.json", VenueDashboard.Json);

        // Act
        var run = DocumentationCommandLineRun.Invoke(
            workspace.RootPath, ["grafana", "verify", "--url", "http://127.0.0.1:1", "--dashboards", "dashboards"]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("Dashboard verification failed:", StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_reports_a_checked_in_dashboard_that_is_not_JSON_without_contacting_grafana()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteFile("dashboards/broken.json", "{");

        // Act
        var run = DocumentationCommandLineRun.Invoke(
            workspace.RootPath, ["grafana", "verify", "--url", "http://127.0.0.1:1", "--dashboards", "dashboards"]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("Dashboard verification failed:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verifier_runs_each_target_through_the_datasource_proxy_and_judges_series()
    {
        // Arrange
        using var grafana = new FakeGrafana(provisioned: true, series: 0);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var verifier = new GrafanaQueryVerifier(grafana.Client, FakeGrafana.Address, 1_000_000, output, error);

        // Act
        var failures = await verifier.Verify(null, new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);

        // Assert
        failures.ShouldBe(["venue-rooms/Open rooms"]);
        grafana.Requests.ShouldContain(request => request.Contains("/api/datasources/proxy/uid/Prometheus/api/v1/query?query=", StringComparison.Ordinal));
        output.ToString().ShouldContain("FAIL venue-rooms/Open rooms", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sum(increase(venue_rooms_open[$__range]))", "[1h]")]
    [InlineData("sum(rate(venue_rooms_open[$__rate_interval]))", "[5m]")]
    [InlineData("sum(rate(venue_rooms_open[$__interval]))", "[1m]")]
    public async Task Verifier_resolves_the_grafana_time_variables_before_it_queries_prometheus(string expression, string expectedRange)
    {
        // Arrange
        using var grafana = new FakeGrafana(provisioned: true, series: 1, expression: expression);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var verifier = new GrafanaQueryVerifier(grafana.Client, FakeGrafana.Address, 1_000_000, output, error);

        // Act
        await verifier.Verify(null, new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);

        // Assert
        var queries = grafana.Requests
            .Where(request => request.Contains("/api/v1/query?query=", StringComparison.Ordinal))
            .Select(Uri.UnescapeDataString)
            .ToArray();
        var query = queries.ShouldHaveSingleItem();
        query.ShouldContain(expectedRange, StringComparison.Ordinal);
        query.ShouldNotContain("$__", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verifier_accepts_idle_panels_without_series_and_passes_with_series()
    {
        // Arrange
        using var idle = new FakeGrafana(provisioned: true, series: 0, mode: "idle-ok");
        using var busy = new FakeGrafana(provisioned: true, series: 3);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var idleFailures = await new GrafanaQueryVerifier(idle.Client, FakeGrafana.Address, 1_000_000, output, error)
            .Verify("venue-rooms", new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);
        var busyFailures = await new GrafanaQueryVerifier(busy.Client, FakeGrafana.Address, 1_000_000, output, error)
            .Verify("venue-rooms", new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);

        // Assert
        idleFailures.ShouldBeEmpty();
        busyFailures.ShouldBeEmpty();
        output.ToString().ShouldContain("All panel queries verified.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verifier_fails_a_dashboard_that_is_not_file_provisioned()
    {
        // Arrange
        using var grafana = new FakeGrafana(provisioned: false, series: 1);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var verifier = new GrafanaQueryVerifier(grafana.Client, FakeGrafana.Address, 1_000_000, output, error);

        // Act
        var failures = await verifier.Verify("venue-rooms", new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);

        // Assert
        failures.ShouldBe(["venue-rooms"]);
        error.ToString().ShouldContain("requires a file-provisioned dashboard", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verifier_fails_when_the_live_targets_differ_from_the_checked_in_file()
    {
        // Arrange
        using var grafana = new FakeGrafana(provisioned: true, series: 1);
        using var checkedIn = JsonDocument.Parse(VenueDashboard.Json.Replace("venue_rooms_open", "venue_rooms_closed", StringComparison.Ordinal));
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var verifier = new GrafanaQueryVerifier(grafana.Client, FakeGrafana.Address, 1_000_000, output, error);

        // Act
        var failures = await verifier.Verify("venue-rooms", new Dictionary<string, JsonDocument> { ["venue-rooms"] = checkedIn }, TestContext.Current.CancellationToken);

        // Assert
        failures.ShouldBe(["venue-rooms"]);
        error.ToString().ShouldContain("differ from the checked-in dashboard", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verifier_lists_the_provisioned_dashboards_when_no_uid_is_given()
    {
        // Arrange
        using var grafana = new FakeGrafana(provisioned: true, series: 1);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var verifier = new GrafanaQueryVerifier(grafana.Client, FakeGrafana.Address, 1_000_000, output, error);

        // Act
        var failures = await verifier.Verify(null, new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);

        // Assert
        failures.ShouldBeEmpty();
        grafana.Requests.ShouldContain(request => request.StartsWith("/api/search", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Verifier_checks_loki_and_tempo_targets_and_reports_a_failing_datasource()
    {
        // Arrange
        using var grafana = new FakeGrafana(provisioned: true, series: 1, datasourceType: "loki");
        using var tempo = new FakeGrafana(provisioned: true, series: 1, datasourceType: "tempo");
        using var broken = new FakeGrafana(provisioned: true, series: 1, failQueries: true);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var lokiFailures = await new GrafanaQueryVerifier(grafana.Client, FakeGrafana.Address, 1_000_000, output, error)
            .Verify("venue-rooms", new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);
        var tempoFailures = await new GrafanaQueryVerifier(tempo.Client, FakeGrafana.Address, 1_000_000, output, error)
            .Verify("venue-rooms", new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);
        var brokenFailures = await new GrafanaQueryVerifier(broken.Client, FakeGrafana.Address, 1_000_000, output, error)
            .Verify("venue-rooms", new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);

        // Assert
        lokiFailures.ShouldBeEmpty();
        tempoFailures.ShouldBeEmpty();
        brokenFailures.ShouldBe(["venue-rooms/Open rooms"]);
        grafana.Requests.ShouldContain(request => request.Contains("/loki/api/v1/query_range", StringComparison.Ordinal));
        tempo.Requests.ShouldContain(request => request.Contains("/api/search?q=", StringComparison.Ordinal));
        error.ToString().ShouldContain("HTTP 500", StringComparison.Ordinal);
    }

    [Fact]
    public void Credentials_are_sent_only_over_https_or_to_loopback()
    {
        // Arrange
        var loopback = new Uri("http://127.0.0.1:3000");
        var remoteHttp = new Uri("http://grafana.example");
        var remoteHttps = new Uri("https://grafana.example");

        // Act
        using var loopbackClient = GrafanaQueryVerifier.CreateClient(loopback, "user", "pw");
        using var httpClient = GrafanaQueryVerifier.CreateClient(remoteHttp, "user", "pw");
        using var httpsClient = GrafanaQueryVerifier.CreateClient(remoteHttps, "user", "pw");
        using var anonymous = GrafanaQueryVerifier.CreateClient(remoteHttps, null, null);

        // Assert
        loopbackClient.DefaultRequestHeaders.Authorization.ShouldNotBeNull();
        httpsClient.DefaultRequestHeaders.Authorization.ShouldNotBeNull();
        httpClient.DefaultRequestHeaders.Authorization.ShouldBeNull();
        anonymous.DefaultRequestHeaders.Authorization.ShouldBeNull();
    }
}
