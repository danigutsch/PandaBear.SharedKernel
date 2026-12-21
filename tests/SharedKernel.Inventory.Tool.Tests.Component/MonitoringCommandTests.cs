using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the public command against each fixed monitoring protocol and its independent origins.</summary>
public sealed class MonitoringCommandTests
{
    private static readonly string[] Names = ["primary-browser", "primary-notifications", "primary-direct-health", "primary-direct-statuses",
        "primary-topic", "standby-health", "standby-browser", "standby-notifications", "standby-topic"];

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task Each_native_response_controls_its_own_result_and_the_remaining_checks_still_run(int rejected)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        for (var index = 0; index < Names.Length; index++)
        {
            native.Enqueue(MonitoringCommandFixture.Reply(index, rejected == index, null));
        }

        // Act
        var (exit, output, error) = await MonitoringCommandFixture.Invoke(native);

        // Assert
        exit.ShouldBe(rejected < 0 ? 0 : 1, error);
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(rejected < 0 ? 9 : 8);
        if (rejected >= 0)
        {
            error.ShouldContain("FAIL " + Names[rejected], StringComparison.Ordinal);
            error.ShouldContain("502", StringComparison.Ordinal);
        }

        native.Requests.Select(static item => item.Message.RequestUri!.Host).ShouldBe(
            ["uptime.workshop.example", "alerts.workshop.example", "192.0.2.83", "192.0.2.83", "alerts.workshop.example",
                "watch.workshop.example", "watch.workshop.example", "pager.workshop.example", "pager.workshop.example"]);
        native.Requests.Select(static item => item.PathAndQuery).ShouldBe(
            ["/", "/v1/health", "/health", "/api/v1/endpoints/statuses", "/workshop-alerts", "/health", "/", "/v1/health", "/workshop-alerts"]);
        native.Requests.Where(static item => item.Method == HttpMethod.Post).Select(static item => item.Body).ShouldBe(
            ["monitoring-smoke probe", "monitoring-smoke probe"]);
        native.Requests.All(static item => item.Message.Headers.Authorization is null && !item.Message.Headers.Contains("Cookie")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("FAIL", 0, "relative", "authorization")]
    [InlineData("FAIL", 0, "origin", "authorization")]
    [InlineData("FAIL", 0, "path", "authorization path")]
    [InlineData("FAIL", 1, "type", "healthy")]
    [InlineData("FAIL", 1, "oversize", "64 KiB")]
    [InlineData("UNPROVEN", 1, "json", "could not be read")]
    [InlineData("FAIL", 5, "down", "status")]
    [InlineData("FAIL", 7, "array", "healthy")]
    [InlineData("FAIL", 6, "missing", "X-Frame-Options")]
    [InlineData("FAIL", 6, "forbidden", "Server")]
    public async Task A_matching_status_still_requires_the_declared_application_evidence(string label, int failed, string change, string expected)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        for (var index = 0; index < Names.Length; index++)
        {
            native.Enqueue(MonitoringCommandFixture.Reply(index, false, index == failed ? change : null));
        }

        // Act
        var (exit, _, error) = await MonitoringCommandFixture.Invoke(native);

        // Assert
        exit.ShouldBe(label == "FAIL" ? 1 : 2);
        error.ShouldContain(label + " " + Names[failed], StringComparison.Ordinal);
        error.ShouldContain(expected, StringComparison.Ordinal);
        error.ShouldNotContain("private-body", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unknown", "10")]
    [InlineData("workshop", "0")]
    [InlineData("workshop", "NaN")]
    public async Task Invalid_pair_or_timeout_sends_no_requests(string pair, string timeout)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();

        // Act
        var (exit, _, _) = await MonitoringCommandFixture.Invoke(native, pair, timeout);

        // Assert
        exit.ShouldBe(2);
        native.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, "could not be read")]
    [InlineData(true, "timed out")]
    public async Task Each_unavailable_application_reports_a_failure_without_disclosing_the_native_exception(bool timeout, string diagnostic)
    {
        // Arrange
        Exception failure = timeout ? new TaskCanceledException("private-body") : new HttpRequestException("private-body");
        using var native = TestHttpMessageHandler.FromException(failure);

        // Act
        var (exit, _, error) = await MonitoringCommandFixture.Invoke(native);

        // Assert
        exit.ShouldBe(2);
        error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(9);
        error.ShouldContain(diagnostic, StringComparison.Ordinal);
        error.ShouldNotContain("private-body", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("local", 0, 10)]
    [InlineData("foreign", 1, 9)]
    [InlineData("missing", 1, 9)]
    [InlineData("loop", 1, 19)]
    public async Task Health_redirects_remain_bounded_and_on_the_selected_application(string scenario, int expected, int requests)
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        native.Enqueue(MonitoringCommandFixture.Reply(0, false, null));
        var responses = scenario == "loop" ? 11 : 1;
        for (var index = 0; index < responses; index++)
        {
            native.Enqueue(MonitoringCommandFixture.Redirect(scenario));
        }

        if (scenario == "local")
        {
            native.Enqueue(MonitoringCommandFixture.Reply(1, false, null));
        }

        for (var index = 2; index < Names.Length; index++)
        {
            native.Enqueue(MonitoringCommandFixture.Reply(index, false, null));
        }

        // Act
        var (exit, _, error) = await MonitoringCommandFixture.Invoke(native);

        // Assert
        exit.ShouldBe(expected, error);
        native.Requests.Count.ShouldBe(requests);
        native.Requests.Any(static item => item.Message.RequestUri!.Host == "other.example").ShouldBeFalse();
    }

    [Fact]
    public async Task Topic_verification_never_replays_a_publication_to_a_redirect_destination()
    {
        // Arrange
        using var native = new TestHttpMessageHandler();
        for (var index = 0; index < Names.Length; index++)
        {
            native.Enqueue(index == 4 ? MonitoringCommandFixture.Redirect("local") : MonitoringCommandFixture.Reply(index, false, null));
        }

        // Act
        var (exit, _, error) = await MonitoringCommandFixture.Invoke(native);

        // Assert
        exit.ShouldBe(1);
        error.ShouldContain("primary-topic", StringComparison.Ordinal);
        native.Requests.Count.ShouldBe(9);
    }

}
