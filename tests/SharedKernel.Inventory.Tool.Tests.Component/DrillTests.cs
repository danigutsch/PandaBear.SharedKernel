namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the drill plan arithmetic against the declared window, and the report against a store that answers by query.</summary>
public sealed class DrillTests
{
    [Fact]
    public async Task A_plan_prints_the_arithmetic_of_the_declared_window_and_the_latest_start()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(DrillFixture.PlanArguments("2026-09-01T00:30"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("window        23:00-06:00 local (7h00m)", StringComparison.Ordinal);
        result.Output.ShouldContain("down for      6h25m", StringComparison.Ordinal);
        result.Output.ShouldContain("latest start  23:35", StringComparison.Ordinal);
        result.Output.ShouldContain("stop at       00:30", StringComparison.Ordinal);
        result.Output.ShouldContain("restart at    06:55", StringComparison.Ordinal);
        result.Output.ShouldContain("verdict       REFUSE", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_window_that_wraps_past_midnight_is_one_interval_whichever_side_of_midnight_the_stop_is_on()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var late = await f.Run(DrillFixture.PlanArguments("2026-08-31T23:10", "--refuse-outside-window"));

        // Assert
        late.ShouldNotLeakSecrets();
        late.ShouldSucceed();
        late.Output.ShouldContain("verdict       PROCEED - stop at 23:10, back at 05:35, 0h25m before the window closes at 06:00.", StringComparison.Ordinal);
        late.Output.ShouldContain("(arm the restart before the stop, unit canary-restart)", StringComparison.Ordinal);
        late.Output.ShouldContain("latest start  23:35", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stop_too_late_inside_the_window_is_refused_with_the_arithmetic()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(DrillFixture.PlanArguments("2026-09-01T02:00", "--refuse-outside-window"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("REFUSED: 02:00 is inside the window but past the latest start of 23:35: 6h25m of down time from now brings the source back at 08:25, after the window closes at 06:00.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stop_outside_the_window_names_the_window_and_is_a_preview_without_the_refusal_flag()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var preview = await f.Run(DrillFixture.PlanArguments("2026-09-01T12:00"));

        // Assert
        preview.ShouldNotLeakSecrets();
        preview.ShouldSucceed();
        preview.Output.ShouldContain("verdict       REFUSE - 12:00 is outside the 23:00-06:00 window, so the drill waits for it.", StringComparison.Ordinal);
        var refused = await f.Run(DrillFixture.PlanArguments("2026-09-01T12:00", "--refuse-outside-window"));
        refused.ShouldNotLeakSecrets();
        refused.ExitCode.ShouldBe(1);
        refused.Error.ShouldContain("REFUSED: 12:00 is outside the 23:00-06:00 window", StringComparison.Ordinal);
        f.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_same_day_window_and_a_window_of_a_full_day_are_planned_too()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var day = DrillFixture.Declaration.Replace("start: \"23:00\"", "start: \"01:00\"", StringComparison.Ordinal).Replace("end: \"06:00\"", "end: \"13:00\"", StringComparison.Ordinal);
        var run = await f.Run(DrillFixture.PlanArguments("2026-09-01T02:00", "--refuse-outside-window"), day);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(0);
        var full = DrillFixture.Declaration.Replace("start: \"23:00\"", "start: \"06:00\"", StringComparison.Ordinal);
        var result = await f.Run(DrillFixture.PlanArguments("2026-09-01T07:00"), full);
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("window        06:00-06:00 local (24h00m)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_at_the_plan_uses_the_local_time_of_the_clock()
    {
        // Arrange
        using var f = new DrillFixture { Now = new DateTime(2026, 9, 1, 23, 10, 0, DateTimeKind.Unspecified) };

        // Act
        var result = await f.Run(["plan", "--refuse-outside-window"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("stop at       23:10", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tomorrow")]
    [InlineData("2026-09-01T12:00+02:00")]
    [InlineData("")]
    public async Task An_unreadable_at_time_is_refused(string at)
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(DrillFixture.PlanArguments(at));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("--at is a local time", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("alert: CanaryStale", "alert: \"Bad Name\"")]
    [InlineData("requiredDownSeconds: 22500", "requiredDownSeconds: 0")]
    [InlineData("requiredDownSeconds: 22500", "requiredDownSeconds: 99999999")]
    [InlineData("restartMarginSeconds: 600", "restartMarginSeconds: -1")]
    [InlineData("start: \"23:00\"", "start: \"24:00\"")]
    [InlineData("start: \"23:00\"", "start: \"7\"")]
    [InlineData("metricsUrl: http://metrics.example.test:8428", "metricsUrl: http://user:pw@metrics.example.test:8428")]
    [InlineData("metricsUrl: http://metrics.example.test:8428", "metricsUrl: ftp://metrics.example.test")]
    [InlineData("notificationIntegration: webhook", "notificationIntegration: \"web\\\"hook\"")]
    [InlineData("restartUnit: canary-restart", "restartUnit: \"a b\"")]
    [InlineData("version: 1", "version: 2")]
    [InlineData("alert: CanaryStale", "alert: CanaryStale\nsurprise: 1")]
    public async Task An_invalid_declaration_is_refused_by_plan_and_by_report(string from, string to)
    {
        // Arrange
        using var f = new DrillFixture();
        var declaration = DrillFixture.Declaration.Replace(from, to, StringComparison.Ordinal);

        // Act
        var plan = await f.Run(DrillFixture.PlanArguments("2026-09-01T00:30"), declaration);

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ExitCode.ShouldBe(2);
        plan.Error.ShouldContain("Invalid drill declaration", StringComparison.Ordinal);
        var run = await f.Run(["report"], declaration);
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(2);
        f.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_report_of_a_drill_that_fired_lists_what_else_fired_and_the_notifications()
    {
        // Arrange
        using var f = new DrillFixture();
        f.Series("ALERTS{alertname=\"CanaryStale\"", """[{"metric":{"alertname":"CanaryStale","alertstate":"firing"},"value":[1,"1"]}]""");
        f.Series("count by (alertname, severity)", """[{"metric":{"alertname":"TargetDown","severity":"warning"},"value":[1,"1"]},{"metric":{"alertname":"CanaryStale","severity":"warning"},"value":[1,"1"]}]""");
        f.Series("alertmanager_notifications_failed_total", """[{"metric":{},"value":[1,"0"]}]""");
        f.Series("alertmanager_notifications_total", """[{"metric":{},"value":[1,"3"]}]""");

        // Act
        var result = await f.Run(["report"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("drill record, last 12h", StringComparison.Ordinal);
        result.Output.ShouldContain("CanaryStale reached firing: YES", StringComparison.Ordinal);
        result.Output.ShouldContain("notifications (webhook): 3 sent, 0 failed", StringComparison.Ordinal);
        result.Output.ShouldContain("ALSO firing in the window: TargetDown(warning) - this is what WAS firing", StringComparison.Ordinal);
        result.Output.ShouldNotContain("VERDICT", StringComparison.Ordinal);
        f.Queries.Count.ShouldBe(4);
        f.Queries.ShouldContain("max_over_time(ALERTS{alertname=\"CanaryStale\",alertstate=\"firing\"}[12h])");
        f.Queries.ShouldContain("sum(increase(alertmanager_notifications_total{integration=\"webhook\"}[12h]))");
    }

    [Fact]
    public async Task A_report_without_a_lookback_is_refused_because_the_lookback_is_the_sites_choice()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(["report"], withoutWindow: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("--window", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_quiet_window_is_not_a_pass()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(["report", "--window", "6h"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("CanaryStale reached firing: NO - the source was not down long enough", StringComparison.Ordinal);
        result.Output.ShouldContain("ALSO firing in the window: nothing else", StringComparison.Ordinal);
        result.Output.ShouldContain("notifications (webhook): 0 sent, 0 failed", StringComparison.Ordinal);
        result.Output.ShouldContain("VERDICT: nothing was proven. A quiet window is not a pass.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_declared_integration_only_two_questions_are_asked()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(["report"], DrillFixture.Declaration.Replace("\nnotificationIntegration: webhook", string.Empty, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldNotContain("notifications", StringComparison.Ordinal);
        f.Queries.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_label_that_carries_control_characters_is_escaped_before_it_is_printed()
    {
        // Arrange
        using var f = new DrillFixture();
        f.Series("count by (alertname, severity)", """[{"metric":{"alertname":"Odd\u001b[31mName","severity":"x\ny"},"value":[1,"1"]},{"metric":{"value":"no alertname"},"value":[1,"1"]}]""");

        // Act
        var result = await f.Run(["report"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldNotContain('\u001b');
        result.Output.ShouldContain("?(?)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_that_cannot_be_read_is_unproven_and_never_a_quiet_drill()
    {
        // Arrange
        using var f = new DrillFixture { Fault = true };

        // Act
        var result = await f.Run(["report"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("UNPROVEN: The metrics query could not be completed.", StringComparison.Ordinal);
        result.Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_query_is_rejected_and_a_malformed_result_is_unproven()
    {
        // Arrange
        using var f = new DrillFixture { Status = System.Net.HttpStatusCode.BadRequest };

        // Act
        var refused = await f.Run(["report"]);

        // Assert
        refused.ShouldNotLeakSecrets();
        refused.ExitCode.ShouldBe(2);
        refused.Error.ShouldContain("REJECTED: ", StringComparison.Ordinal);
        using var g = new DrillFixture();
        g.Series("ALERTS{alertname", "{\"not\":\"an array\"}");
        var malformed = await g.Run(["report"]);
        malformed.ShouldNotLeakSecrets();
        malformed.ExitCode.ShouldBe(2);
        malformed.Error.ShouldContain("UNPROVEN: the native result did not have the expected shape.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0h")]
    [InlineData("12")]
    [InlineData("12x")]
    [InlineData("1h]")]
    [InlineData("123456h")]
    public async Task A_window_that_could_not_sit_inside_a_query_bracket_is_refused_without_a_request(string window)
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(["report", "--window", window]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("REJECTED", StringComparison.Ordinal);
        f.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_report_needs_a_declared_store_and_a_sane_timeout()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var none = await f.Run(["report"], DrillFixture.Declaration.Replace("\nmetricsUrl: http://metrics.example.test:8428", string.Empty, StringComparison.Ordinal));

        // Assert
        none.ShouldNotLeakSecrets();
        none.ExitCode.ShouldBe(2);
        var run = await f.Run(["report", "--timeout", "0"]);
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(2);
        f.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("alert: _Leading_underscore-1.x", 0)]
    [InlineData("alert: 1Leading", 2)]
    [InlineData("alert: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", 2)]
    public async Task An_alert_name_is_a_name_that_cannot_break_out_of_a_query(string alert, int exitCode)
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var declaration = DrillFixture.Declaration.Replace("alert: CanaryStale", alert, StringComparison.Ordinal);
        var run = await f.Run(DrillFixture.PlanArguments("2026-09-01T12:00"), declaration);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(exitCode);
    }

    [Theory]
    [InlineData("metricsUrl: http://metrics.example.test:8428/?q=1")]
    [InlineData("metricsUrl: http://metrics.example.test:8428/#frag")]
    public async Task A_store_address_with_a_query_or_a_fragment_is_refused(string endpoint)
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(["report"], DrillFixture.Declaration.Replace("metricsUrl: http://metrics.example.test:8428", endpoint, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        f.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("90s")]
    [InlineData("30m")]
    [InlineData("12h")]
    [InlineData("7d")]
    [InlineData("2w")]
    public async Task Every_unit_of_a_window_is_asked_of_the_store_as_written(string window)
    {
        // Arrange
        using var f = new DrillFixture();

        // Act, Assert
        var run = await f.Run(["report", "--window", window]);
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(0);
        f.Queries.ShouldContain($"max_over_time(ALERTS{{alertname=\"CanaryStale\",alertstate=\"firing\"}}[{window}])");
    }

    [Fact]
    public async Task A_plan_without_a_restart_unit_does_not_name_one()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(DrillFixture.PlanArguments("2026-09-01T00:30"), DrillFixture.Declaration.Replace("\nrestartUnit: canary-restart", string.Empty, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ReplaceLineEndings("\n").ShouldContain("restart at    06:55\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026-08-31T22:59", false)]
    [InlineData("2026-08-31T23:00", true)]
    [InlineData("2026-08-31T23:35", true)]
    [InlineData("2026-08-31T23:36", false)]
    [InlineData("2026-09-01T05:59", false)]
    [InlineData("2026-09-01T06:00", false)]
    [InlineData("2026-09-01T12:00:30", false)]
    public async Task The_edges_of_the_window_and_of_the_latest_start_are_exact(string at, bool allowed)
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(DrillFixture.PlanArguments(at, "--refuse-outside-window"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(allowed ? 0 : 1, result.Output);
    }

    [Fact]
    public async Task A_missing_declaration_is_refused_without_naming_a_path()
    {
        // Arrange
        using var f = new DrillFixture();

        // Act
        var result = await f.Run(["report"], missing: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("Invalid drill declaration.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_that_never_answers_is_unproven_after_the_deadline()
    {
        // Arrange
        using var f = new DrillFixture { Hang = true };

        // Act
        var result = await f.Run(["report", "--timeout", "0.05"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("UNPROVEN: The metrics query timed out.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_label_that_is_not_text_and_a_value_that_is_null_read_as_unknown_and_zero()
    {
        // Arrange
        using var f = new DrillFixture();
        f.Series("count by (alertname, severity)", """[{"metric":{"alertname":"Odd","severity":5},"value":[1,"1"]}]""");
        f.Series("alertmanager_notifications_total", """[{"metric":{},"value":[1,null]}]""");

        // Act
        var result = await f.Run(["report"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("Odd(?)", StringComparison.Ordinal);
        result.Output.ShouldContain("0 sent", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_report_works_over_the_real_transport_against_a_store_that_listens()
    {
        // Arrange
        using var store = new LoopbackMetricsStore();
        using var f = new DrillFixture { RealTransport = true };

        // Act
        var result = await f.Run(["report"], DrillFixture.Declaration.Replace("metrics.example.test:8428", $"127.0.0.1:{store.Port}", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("CanaryStale reached firing: NO", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plan_without_at_asks_the_system_clock_and_always_reaches_a_verdict()
    {
        // Arrange
        using var f = new DrillFixture { SystemClock = true };

        // Act
        var result = await f.Run(["plan"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("verdict       ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_window_shorter_than_the_drill_never_allows_one()
    {
        // Arrange
        using var f = new DrillFixture();
        var short30 = DrillFixture.Declaration.Replace("end: \"06:00\"", "end: \"23:30\"", StringComparison.Ordinal);

        // Act
        var result = await f.Run(DrillFixture.PlanArguments("2026-09-01T23:45", "--refuse-outside-window"), short30);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        var run = await f.Run(DrillFixture.PlanArguments("2026-09-01T23:10", "--refuse-outside-window"), short30);
        run.ShouldNotLeakSecrets();
        run.Error.ShouldContain("past the latest start", StringComparison.Ordinal);
    }
}
