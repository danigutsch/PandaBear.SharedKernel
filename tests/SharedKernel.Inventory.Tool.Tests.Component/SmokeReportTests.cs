using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks how verdicts are labelled and how a report of several verdicts turns into one exit code.</summary>
public sealed class SmokeReportTests
{
    [Fact]
    public async Task A_report_of_passes_is_a_success()
    {
        // Arrange
        using var output = new InvariantStringWriter();
        var report = new SmokeReport(new InvocationConfiguration { Output = output, Error = output }, TestContext.Current.CancellationToken);

        // Act
        await report.Add(SmokeVerdict.Pass("proven"));

        // Assert
        report.ExitCode.ShouldBe(0);
        report.Failed.ShouldBeFalse();
    }

    [Fact]
    public async Task Each_verdict_has_its_own_label_and_only_a_pass_goes_to_standard_output()
    {
        // Arrange
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var report = new SmokeReport(new InvocationConfiguration { Output = output, Error = error }, TestContext.Current.CancellationToken);

        // Act
        await report.Add(SmokeVerdict.Pass("proven"));
        await report.Add(SmokeVerdict.Fail("wrong"));
        await report.Add(SmokeVerdict.Unproven("unknown"));

        // Assert
        output.ToString().ReplaceLineEndings("\n").ShouldBe("OK proven\n");
        error.ToString().ReplaceLineEndings("\n").ShouldBe("FAIL wrong\nUNPROVEN unknown\n");
    }

    [Theory]
    [InlineData(1, 0, 1)]
    [InlineData(2, 1, 2)]
    [InlineData(1, 2, 2)]
    public async Task The_highest_code_wins_in_any_order(int first, int second, int expected)
    {
        // Arrange
        using var output = new InvariantStringWriter();
        var report = new SmokeReport(new InvocationConfiguration { Output = output, Error = output }, TestContext.Current.CancellationToken);

        // Act
        await report.Add(new SmokeVerdict(first, "checked"));
        await report.Add(new SmokeVerdict(second, "checked"));

        // Assert
        report.ExitCode.ShouldBe(expected);
        report.Failed.ShouldBeTrue();
    }
}
