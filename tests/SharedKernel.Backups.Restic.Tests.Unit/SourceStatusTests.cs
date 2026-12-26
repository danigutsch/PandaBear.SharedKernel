using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the age check of the backups of the current machine.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupStatus")]
[SupportedOSPlatform("linux")]
public sealed class SourceStatusTests : IDisposable
{
    private readonly BackupScenario _scenario = new();

    [LinuxFact]
    public async Task A_snapshot_within_the_maximum_age_passes()
    {
        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Passed, finding.Message);
        finding.Name.ShouldBe("home");
        finding.Message.ShouldContain("2026-11-19T12:00:00", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_snapshot_older_than_the_maximum_age_fails()
    {
        // Arrange
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now.AddDays(-3).AddSeconds(-1), _scenario.Home);

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Failed);
        finding.Message.ShouldContain("older than 3 days", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_snapshot_with_exactly_the_maximum_age_passes()
    {
        // Arrange
        _scenario.MaxAge = "1";

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Passed, finding.Message);
    }

    [LinuxFact]
    public async Task A_snapshot_from_the_future_is_refused()
    {
        // Arrange
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now.AddSeconds(1), _scenario.Home);

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        finding.Message.ShouldContain("future", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Another_directory_does_not_count_as_the_source()
    {
        // Arrange
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now, _scenario.Home + "/below");

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Failed);
        finding.Message.ShouldContain("No snapshot", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_newer_proof_snapshot_does_not_hide_a_full_one()
    {
        // Arrange
        var full = BackupScenario.Row(BackupScenario.Now.AddDays(-2), _scenario.Home, 'b');
        var proof = BackupScenario.Row(BackupScenario.Now, _scenario.Home, 'c', """["proof"]""");
        _scenario.Snapshots = $"[{full},{proof}]";

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Passed, finding.Message);
        finding.Message.ShouldContain(new string('b', 64), StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Only_proof_snapshots_fail()
    {
        // Arrange
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now, _scenario.Home, tags: """["proof"]""");

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Failed);
        finding.Message.ShouldContain("only proof snapshots", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData(10, BackupVerdict.Failed, "has no repository")]
    [InlineData(1, BackupVerdict.Refused, "exit code 1")]
    public async Task A_failure_of_restic_is_reported_without_its_output(int exitCode, BackupVerdict verdict, string message)
    {
        // Arrange
        _scenario.ListExitCode = exitCode;

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(verdict);
        finding.Message.ShouldContain(message, StringComparison.Ordinal);
        finding.Message.Contains(BackupScenario.RepositoryPassword, StringComparison.Ordinal).ShouldBeFalse();
    }

    [LinuxTheory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""[{"time":"2026-11-19T12:00:00","paths":["HOME"],"id":"ID"}]""")]
    [InlineData("""[{"time":"2026-11-19T12:00:00Z","paths":["HOME"],"id":"short"}]""")]
    [InlineData("""[{"time":"2026-11-19T12:00:00Z","paths":[],"id":"ID"}]""")]
    [InlineData("""[{"time":"2026-11-19T12:00:00Z","paths":[null],"id":"ID"}]""")]
    [InlineData("""[{"time":"2026-11-19T12:00:00Z","paths":["line\nbreak"],"id":"ID"}]""")]
    [InlineData("""[{"time":"yesterdayZ","paths":["HOME"],"id":"ID"}]""")]
    [InlineData("""[{"time":"2026-11-19T12:00:00Z","paths":["HOME"]}]""")]
    [InlineData("[null]")]
    public async Task A_list_of_snapshots_that_is_not_understood_is_refused(string list)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(list);
        _scenario.Snapshots = list.Replace("HOME", _scenario.Home, StringComparison.Ordinal).Replace("ID", new string('a', 64), StringComparison.Ordinal);

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        finding.Message.ShouldContain("list of snapshots", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
