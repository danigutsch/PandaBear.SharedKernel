using System.Globalization;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests which report of a backup is a problem.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupWorker")]
public sealed class BackupReportCheckTests : IDisposable
{
    private const string Unreadable = "The backup report could not be read.";

    private readonly BackupReportScenario _scenario = new();

    [Theory]
    [InlineData("complete", 0, null)]
    [InlineData("complete", 72, null)]
    [InlineData("complete", 73, "The last backup report is older than 3 days.")]
    [InlineData("incomplete", 0, "The last backup is incomplete, with 2 errors.")]
    [InlineData("refused", 0, "The last backup is refused, with 2 errors.")]
    [InlineData("failed", 0, "The last backup is failed, with 2 errors.")]
    [InlineData("example", 0, "The last backup is failed, with 2 errors.")]
    public async Task Only_a_recent_report_of_a_complete_backup_has_no_problem(string result, int ageHours, string? expected)
    {
        // Arrange
        var finished = BackupReportScenario.Now.AddHours(-ageHours).ToString("O", CultureInfo.InvariantCulture);
        _scenario.Write($$"""{ "result": "{{result}}", "finished": "{{finished}}", "errors": 2 }""");

        // Act
        var problem = await _scenario.Check();

        // Assert
        problem.ShouldBe(expected);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{ "result": 1 }""")]
    [InlineData("""{ "result": "complete" }""")]
    [InlineData("""{ "result": "complete", "finished": 1 }""")]
    [InlineData("""{ "result": "complete", "finished": "yesterday" }""")]
    [InlineData("""{ "result": "complete", "finished": "2026-11-20T12:00:00Z" }""")]
    [InlineData("""{ "result": "complete", "finished": "2026-11-20T12:00:00Z", "errors": "none" }""")]
    [InlineData("""{ "result": "complete", "finished": "2026-11-20T12:00:00Z", "errors": 0.5 }""")]
    public async Task A_file_that_is_not_a_report_is_a_problem(string content)
    {
        // Arrange
        _scenario.Write(content);

        // Act
        var problem = await _scenario.Check();

        // Assert
        problem.ShouldBe(Unreadable);
    }

    [Fact]
    public async Task A_missing_report_is_a_problem()
    {
        // Act
        var problem = await _scenario.Check();

        // Assert
        problem.ShouldBe(Unreadable);
    }

    [Fact]
    public async Task A_report_larger_than_the_limit_is_a_problem()
    {
        // Arrange
        _scenario.Write(new string(' ', (1024 * 1024) + 1));

        // Act
        var problem = await _scenario.Check();

        // Assert
        problem.ShouldBe(Unreadable);
    }

    [Fact]
    public async Task A_relative_path_is_a_problem()
    {
        // Act
        var problem = await _scenario.Check("last-run.json");

        // Assert
        problem.ShouldBe("The path of the backup report is not absolute on this host.");
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
