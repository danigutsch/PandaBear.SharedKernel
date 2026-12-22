using static SharedKernel.Inventory.Tool.Tests.Component.FirmwareSite;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the five states of a firmware roster and the order that is the design: what needs doing first, and no device dropped for having no reader.</summary>
public sealed class FirmwareStatusTests
{
    [Fact]
    public async Task A_device_with_no_reader_is_reported_unknown_with_its_reason_rather_than_dropped()
    {
        // Arrange
        var roster = Roster("{device: router, what: the router, updatePath: human, reader: none, noReaderBecause: \"the router refuses\\n every   authenticated call\", neverReadBecause: no reader}");

        // Act
        var run = await Run(roster, "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("unknown  router: the router - - [human]\n          the router refuses every authenticated call\nunknown=1\n");
    }

    [Fact]
    public async Task A_reading_older_than_the_window_is_stale()
    {
        // Act
        var run = await Run(Roster(Device("a", Reading("5.27", "2026-05-23"), "{version: \"5.27\"}")), "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldStartWith("stale    a: mainboard - 5.27 [human] read 2026-05-23 by lane\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026-06-02", "ok      ")]
    [InlineData("2026-06-01", "stale   ")]
    public async Task The_window_is_counted_in_whole_days_and_the_last_day_of_it_is_not_stale(string readOn, string mark)
    {
        // Act
        var run = await Run(Roster(Device("a", Reading("1", readOn), "{version: \"1\"}")), "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldStartWith(mark, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declared_window_decides_when_a_reading_is_stale()
    {
        // Arrange
        var roster = "version: 1\nstaleAfterDays: 10\ndevices:\n  - " + Device("a", Reading("1", "2026-08-15"), "{version: \"1\"}") + "\n";

        // Act
        var run = await Run(roster, "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldStartWith("stale   ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fresh_reading_that_matches_the_latest_known_is_current()
    {
        // Act
        var run = await Run(Roster(Device("a", Reading("5.27"), "{version: \"5.27\", checkedOn: \"2026-08-31\"}")), "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldBe("ok       a: mainboard - 5.27 [human] read 2026-08-31 by lane\ncurrent=1\n");
    }

    [Fact]
    public async Task A_reading_behind_the_latest_known_is_behind_even_when_it_is_also_old()
    {
        // Act
        var run = await Run(Roster(Device("a", Reading("5.26", "2025-01-01"), "{version: \"5.27\"}")), "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldStartWith("BEHIND   a:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reading_with_no_latest_known_is_unchecked_and_never_current()
    {
        // Arrange
        var roster = Roster("{device: a, what: board, updatePath: human, reader: dmidecode, noReaderBecause: unused, running: " + Reading("M1") + "}");

        // Act
        var run = await Run(roster, "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldBe("unchecked a: board - M1 [human] read 2026-08-31 by lane\n          unused\nunchecked=1\n");
    }

    [Fact]
    public async Task An_old_reading_with_no_latest_known_is_stale_not_unchecked()
    {
        // Act
        var run = await Run(Roster(Device("a", Reading("1", "2025-01-01"))), "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldStartWith("stale   ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_report_puts_what_needs_doing_first_and_then_orders_by_device_and_part()
    {
        // Arrange
        var roster = Roster(
            Device("a", Reading("1"), "{version: \"1\"}"),
            "{device: b, what: x, updatePath: lane, reader: none, noReaderBecause: r, neverReadBecause: r}",
            Device("c", Reading("1"), "{version: \"2\"}", "second"),
            Device("c", Reading("1"), "{version: \"2\"}", "first"),
            Device("Z", Reading("1", "2020-01-01"), "{version: \"1\"}"),
            Device("d", Reading("1")));

        // Act
        var run = await Run(roster, "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldBe(
            "BEHIND   c: first - 1 [human] read 2026-08-31 by lane\n"
            + "BEHIND   c: second - 1 [human] read 2026-08-31 by lane\n"
            + "unknown  b: x - - [lane]\n          r\n"
            + "unchecked d: mainboard - 1 [human] read 2026-08-31 by lane\n"
            + "stale    Z: mainboard - 1 [human] read 2020-01-01 by lane\n"
            + "ok       a: mainboard - 1 [human] read 2026-08-31 by lane\n"
            + "behind=2  unknown=1  unchecked=1  stale=1  current=1\n");
    }

    [Fact]
    public async Task An_empty_roster_says_so()
    {
        // Act
        var run = await Run("version: 1\nstaleAfterDays: 90\ndevices: []\n", "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("no devices in the roster\n");
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task Behind_is_a_failure_only_when_asked_for(bool fail, int exit)
    {
        // Arrange
        string[] option = fail ? ["--fail-on-behind"] : [];

        // Act
        var run = await Run(Roster(Device("a", Reading("1"), "{version: \"2\"}")), ["--today", Today, .. option]);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(exit);
        run.Output.ShouldContain("BEHIND", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_and_stale_devices_do_not_fail_the_sweep()
    {
        // Act
        var run = await Run(Roster(Device("a", string.Empty), Device("b", Reading("1", "2020-01-01"))), "--today", Today, "--fail-on-behind");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
    }

    [Fact]
    public async Task Without_a_date_the_clock_decides_what_today_is()
    {
        // Arrange
        var roster = Roster(Device("a", Reading("1", "2026-08-31"), "{version: \"1\"}"));

        var fresh = await RunAt(roster, new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));

        // Act
        var old = await RunAt(roster, new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

        // Assert
        fresh.Output.ShouldStartWith("ok  ", StringComparison.Ordinal);
        old.Output.ShouldStartWith("stale", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_system_clock_is_the_default()
    {
        // Act
        var run = await Run(Roster(Device("a", Reading("1"), "{version: \"1\"}")));

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldStartWith("stale ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026-8-31")]
    [InlineData("31/08/2026")]
    [InlineData("2026-02-30")]
    [InlineData("yesterday")]
    public async Task A_date_that_is_not_yyyy_mm_dd_is_refused(string today)
    {
        // Act
        var run = await Run(Roster(Device("a", Reading("1"))), "--today", today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBeEmpty();
        run.Error.ShouldBe("--today is a date written yyyy-MM-dd.\n");
    }
}
