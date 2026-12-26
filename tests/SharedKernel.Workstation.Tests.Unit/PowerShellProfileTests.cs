using System.Runtime.Versioning;
using System.Text;
using SharedKernel.IO;
using static SharedKernel.Workstation.Tests.Unit.ReportedProfileScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests the line that a PowerShell profile gets, with a real parser. No profile runs.</summary>
[Trait(TestTraitNames.CapabilityName, "PowerShellProfile")]
[UnsupportedOSPlatform("windows")]
public sealed class PowerShellProfileTests
{
    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_new_profile_has_only_the_line_that_runs_the_managed_script()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();

        // Act
        var report = await StepRun.Apply(profiles.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        profiles.Home.Installed(Script).ShouldBe(Content);
        profiles.Home.Installed(Profile).ShouldBe(profiles.Line + Environment.NewLine);
        await StepRun.ShouldBeSatisfied(profiles.Step());
    }

    [Theory(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    [InlineData("$mine = 1\n", "utf-8", false, "", "\n")]
    [InlineData("$mine = 'caf\u00e9'\r\n$other = 1", "utf-8", true, "\r\n", "")]
    [InlineData("$mine = 1", "utf-16", true, "\n", "")]
    [InlineData("$mine = 1\r\n", "utf-16BE", true, "", "\r\n")]
    [InlineData("$mine = 1\n", "utf-32", true, "", "\n")]
    public async Task Text_of_the_user_keeps_its_encoding_its_line_ends_and_its_last_line_end(string text, string encoding, bool hasMark, string before, string after)
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        var written = Encoding.GetEncoding(encoding);
        byte[] original = [.. hasMark ? written.GetPreamble() : [], .. written.GetBytes(text)];

        // Act
        var report = await StepRun.Apply(profiles.WithProfile(original).Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        var content = await File.ReadAllBytesAsync(profiles.Home.PathOf(Profile), TestContext.Current.CancellationToken);
        content.ShouldBe([.. original, .. written.GetBytes(before + profiles.Line + after)]);
        await StepRun.ShouldBeSatisfied(profiles.Step());
    }

    [Theory(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    [InlineData("if ($x) { return }\nreturn\n$never = 1\n", "if ($x) { return }\n", "return\n$never = 1\n")]
    [InlineData("$mine = 1; exit", "$mine = 1; \n", "exit")]
    [InlineData("throw 'example'\n", "", "throw 'example'\n")]
    public async Task The_line_comes_before_the_statement_that_ends_the_script(string installed, string before, string after)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(installed);
        using ReportedProfileScenario profiles = new();

        // Act
        var report = await StepRun.Apply(profiles.WithProfile(Encoding.UTF8.GetBytes(installed)).Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        profiles.Home.Installed(Profile).ShouldBe($"{before}{profiles.Line}\n{after}");
        await StepRun.ShouldBeSatisfied(profiles.Step());
    }

    [Theory(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    [InlineData(". '{0}'")]
    [InlineData(".   \"{0}\" # mine")]
    [InlineData(". {0}")]
    [InlineData(". '{0}'; return")]
    public async Task A_line_of_the_user_that_names_the_script_counts(string line)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(line);
        using ReportedProfileScenario profiles = new();
        var installed = $"$mine = 1\n{line.Replace("{0}", profiles.Home.PathOf(Script), StringComparison.Ordinal)}\n";

        // Act
        _ = await StepRun.Apply(profiles.WithProfile(Encoding.UTF8.GetBytes(installed)).Step());

        // Assert
        profiles.Home.Installed(Profile).ShouldBe(installed);
        await StepRun.ShouldBeSatisfied(profiles.Step());
    }

    [Theory(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    [InlineData(". \"$HOME/.config/example/profile.ps1\"")]
    [InlineData("# . '{0}'")]
    [InlineData("if ($mine) { . '{0}' }")]
    [InlineData("& '{0}'")]
    [InlineData(". '{0}' example")]
    [InlineData(". '{0}' &")]
    [InlineData(". 'profile.ps1'")]
    [InlineData(". '{0}.other'")]
    [InlineData("$text = @'\n. '{0}'\n'@")]
    public async Task A_line_that_does_not_surely_run_the_script_does_not_count(string line)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(line);
        using ReportedProfileScenario profiles = new();
        var installed = line.Replace("{0}", profiles.Home.PathOf(Script), StringComparison.Ordinal) + "\n";

        // Act
        var report = await StepRun.Apply(profiles.WithProfile(Encoding.UTF8.GetBytes(installed)).Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        profiles.Home.Installed(Profile).ShouldBe($"{installed}{profiles.Line}\n");
    }

    [Theory(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    [InlineData("if (")]
    [InlineData("begin { }\n")]
    public async Task A_profile_that_cannot_take_a_line_stops_the_step(string installed)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(installed);
        using ReportedProfileScenario profiles = new();

        // Act
        var report = await StepRun.Apply(profiles.WithProfile(Encoding.UTF8.GetBytes(installed)).Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("PowerShell could not parse the installed profile, or it has named blocks such as begin. Correct it first.");
        profiles.Home.Installed(Profile).ShouldBe(installed);
        File.Exists(profiles.Home.PathOf(Script)).ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_line_that_the_parser_does_not_find_again_is_not_added()
    {
        // Arrange
        using HomeScenario home = new();
        var program = home.Program("pwsh", $"case \"$5\" in *CurrentUserCurrentHost*) printf '%s' '{home.PathOf(Profile)}' ;; *) printf '%s' '{{\"sources\":[],\"stop\":null}}' ;; esac");
        PowerShellProfile profile = new(new PowerShellProgram(home.Home) { Executable = program }, static _ => { });
        HomeDescent script = new(home.Home, RepositoryPath.Parse(Script), AllowsGroupWrite: true);
        Func<Task> plan = async () => await profile.Plan(script, default, TestContext.Current.CancellationToken);

        // Act
        var exception = await plan.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"The line does not fit into the profile. Add it yourself: . '{home.PathOf(Script)}'");
    }

    [UnixFact]
    public async Task A_profile_in_an_unknown_encoding_stops_the_step()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();

        // Act
        var observation = await StepRun.Plan(profiles.WithProfile([0x23, 0xe9]).Step());

        // Assert
        observation.Reason.ShouldBe("The profile must be UTF-8, or another Unicode text with a byte order mark.");
    }

    [Theory(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    [InlineData("it's")]
    [InlineData("\u2018a\u2019 \u201ab\u201b")]
    [InlineData("$(exit)`n")]
    public async Task The_parser_reads_a_quoted_path_as_it_is(string name)
    {
        // Arrange
        using HomeScenario home = new();
        PowerShellProgram program = new(home.Home);

        // Act
        var syntax = await program.Read(PowerShellProfile.Source($"/example/{name}.ps1"), TestContext.Current.CancellationToken);

        // Assert
        syntax.Sources.ShouldBe([$"/example/{name}.ps1"]);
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
