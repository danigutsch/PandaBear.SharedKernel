using System.Text;
using static SharedKernel.Workstation.Tests.Unit.ProfileScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests the managed block of a PowerShell profile with a real parser. No profile runs.</summary>
[Trait(TestTraitNames.CapabilityName, "PowerShellProfile")]
public sealed class PowerShellProfileTests
{
    [PowerShellFact]
    public async Task A_new_profile_has_only_the_block()
    {
        // Arrange
        using HomeScenario home = new();
        var step = Step(home);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        home.Installed(Target).ShouldBe(Block("\r\n") + "\r\n");
        await StepRun.ShouldBeSatisfied(step);
        step.Notes.ShouldBeEmpty();
    }

    [PowerShellTheory]
    [InlineData("$mine = 1\n", "utf-8", false, "\n", "")]
    [InlineData("$mine = 'caf\u00e9'\r\n$other = 1", "utf-8", true, "\r\n", "\r\n")]
    [InlineData("$mine = 1", "utf-16", true, "\n", "\n")]
    [InlineData("$mine = 1\n", "utf-16BE", true, "\n", "")]
    [InlineData("$mine = 1\n", "utf-32", true, "\n", "")]
    public async Task Text_of_the_user_keeps_its_encoding_and_its_line_ends(string text, string encoding, bool hasMark, string newLine, string added)
    {
        // Arrange
        using HomeScenario home = new();
        var written = Encoding.GetEncoding(encoding);
        byte[] original = [.. hasMark ? written.GetPreamble() : [], .. written.GetBytes(text)];
        home.WithInstalled(Target, string.Empty);
        await File.WriteAllBytesAsync(home.PathOf(Target), original, TestContext.Current.CancellationToken);

        // Act
        var report = await StepRun.Apply(Step(home));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        var content = await File.ReadAllBytesAsync(home.PathOf(Target), TestContext.Current.CancellationToken);
        content.ShouldBe([.. original, .. written.GetBytes(added + Block(newLine) + newLine)]);
    }

    [PowerShellFact]
    public async Task Another_source_replaces_the_block_in_its_place()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Target, $"$before = 1\n{Block("\n", "$old = 1")}\n\n$after = 1");

        // Act
        var report = await StepRun.Apply(Step(home));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        home.Installed(Target).ShouldBe($"$before = 1\n{Block("\n")}\n\n$after = 1");
    }

    [PowerShellFact]
    public async Task The_block_comes_before_the_statement_that_ends_the_script()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Target, "if ($x) { return }\nreturn\n$never = 1\n");
        var step = Step(home);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        home.Installed(Target).ShouldBe($"if ($x) {{ return }}\n{Block("\n")}\nreturn\n$never = 1\n");
        await StepRun.ShouldBeSatisfied(step);
    }

    [PowerShellFact]
    public async Task A_block_that_was_changed_by_hand_is_kept()
    {
        // Arrange
        using HomeScenario home = new();
        var edited = Block("\n").Replace(Body, Body + "\n$mine = 1", StringComparison.Ordinal);
        home.WithInstalled(Target, edited);

        // Act
        var observation = await StepRun.Plan(Step(home));

        // Assert
        observation.Reason.ShouldBe($"{Target}: The managed block was changed by hand. Move your changes out of it, and remove the block with its markers.");
        home.Installed(Target).ShouldBe(edited);
    }

    [PowerShellTheory]
    [InlineData("# BEGIN example\n")]
    [InlineData("# END example\n")]
    [InlineData("# END example\n# BEGIN example\n")]
    [InlineData("# BEGIN example\n# END example\n# BEGIN example\n# END example\n")]
    [InlineData("$x = @'\n# BEGIN example\n# END example\n'@\n")]
    [InlineData("if ($x) {\n# BEGIN example\n# END example\n}\n")]
    [InlineData("return\n# BEGIN example\n# END example\n")]
    public async Task Markers_that_are_not_clear_stop_the_step(string installed)
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Target, installed);

        // Act
        var observation = await StepRun.Plan(Step(home));

        // Assert
        observation.Reason.ShouldBe($"{Target}: The markers of the managed block are repeated, incomplete, or inside other code. Review the profile first.");
    }

    [PowerShellTheory]
    [InlineData("if (")]
    [InlineData("begin { }\n")]
    public async Task A_profile_that_cannot_take_a_block_stops_the_step(string installed)
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Target, installed);

        // Act
        var observation = await StepRun.Plan(Step(home));

        // Assert
        observation.Reason.ShouldBe($"{Target}: PowerShell could not parse the installed profile, or it has named blocks such as begin. Correct it first.");
    }

    [PowerShellFact]
    public async Task A_profile_that_runs_itself_stops_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Target, PowerShellProfile.Source(home.PathOf(Target)));

        // Act
        var observation = await StepRun.Plan(Step(home));

        // Assert
        observation.Reason!.ShouldEndWith("runs itself. Remove that line first.", StringComparison.Ordinal);
    }

    [PowerShellTheory]
    [InlineData("return")]
    [InlineData("if (")]
    [InlineData("using namespace System")]
    [InlineData("# END example")]
    public async Task A_source_that_would_break_the_profile_is_refused(string source)
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Target, "$mine = 1\n");

        // Act
        var observation = await StepRun.Plan(Step(home, source));

        // Assert
        observation.Reason!.ShouldStartWith($"{Target}: The source does not fit into the profile.", StringComparison.Ordinal);
    }

    [PowerShellFact]
    public async Task A_profile_in_an_unknown_encoding_stops_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Target, string.Empty);
        await File.WriteAllBytesAsync(home.PathOf(Target), [0x23, 0xe9], TestContext.Current.CancellationToken);

        // Act
        var observation = await StepRun.Plan(Step(home));

        // Assert
        observation.Reason.ShouldBe($"{Target}: The profile must be UTF-8, or another Unicode text with a byte order mark.");
    }

    [Theory]
    [InlineData("/home/example/x.ps1", ". '/home/example/x.ps1'")]
    [InlineData("/it's/\u2018a\u2019/\u201ab\u201b", ". '/it''s/'\u2018a'\u2019/'\u201ab'\u201b'")]
    public void A_path_cannot_leave_its_quotes(string path, string expected)
    {
        // Act
        var statement = PowerShellProfile.Source(path);

        // Assert
        statement.ShouldBe(expected);
    }
}
