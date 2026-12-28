using System.Globalization;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Tests <c>report</c> on the real command tree.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupsCommands")]
public sealed class ReportCommandTests : IDisposable
{
    private readonly BackupsHarness _harness = new();

    [Theory]
    [InlineData("complete", 0, 0, "no problem")]
    [InlineData("complete", -4, 1, "The last backup report is older than 3 days.")]
    [InlineData("incomplete", 0, 1, "The last backup is incomplete, with 2 errors.")]
    [InlineData("example", 0, 1, "The last backup is failed, with 2 errors.")]
    public async Task A_report_must_be_recent_and_of_a_complete_backup(string result, int days, int exitCode, string expected)
    {
        // Arrange
        var finished = BackupsHarness.Now.AddDays(days).ToString("O", CultureInfo.InvariantCulture);
        _harness.WriteReportConfiguration($$"""{ "result": "{{result}}", "finished": "{{finished}}", "errors": 2 }""");

        // Act
        var run = await _harness.Run("report");

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("{}")]
    public async Task A_report_that_is_missing_or_not_a_report_is_a_problem(string? content)
    {
        // Arrange
        _harness.WriteReportConfiguration(content);

        // Act
        var run = await _harness.Run("report");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("The backup report could not be read.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_problem_is_sent_to_the_declared_address()
    {
        // Arrange
        _harness.WriteReportConfiguration(null);
        _harness.Input = """{ "token": "example-secret" }""";

        // Act
        var run = await _harness.Run("report", "--notify");

        // Assert
        run.ExitCode.ShouldBe(1);
        _harness.Sent.ShouldBe(["https://notify.example.invalid/topic Bearer example-secret The backup report could not be read."]);
    }

    /// <inheritdoc />
    public void Dispose() => _harness.Dispose();
}
