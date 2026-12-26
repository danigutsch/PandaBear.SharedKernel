using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="PowerShellProgram"/> starts PowerShell and what it accepts as an answer.</summary>
[Trait(TestTraitNames.CapabilityName, "PowerShellProfile")]
[UnsupportedOSPlatform("windows")]
public sealed class PowerShellProgramTests
{
    private const string Answer = """{"comments":[1],"sources":[],"stop":2}""";

    [UnixFact]
    public async Task The_script_of_the_user_is_only_on_standard_input()
    {
        // Arrange
        using HomeScenario home = new();
        var seen = home.PathOf("seen");
        PowerShellProgram program = new(home.Home)
        {
            Executable = home.Program("pwsh", $"{{ printf '%s\\n' \"$@\"; env; }} > '{seen}'; cat > '{seen}.input'; printf '%s' '{Answer}'"),
        };

        // Act
        var syntax = await program.Read(new PowerShellQuery("$mine = 'example-value'", [1], []), TestContext.Current.CancellationToken);

        // Assert
        syntax.Comments.ShouldBe([1]);
        syntax.Stop.ShouldBe(2);
        home.Installed("seen").ShouldStartWith("-NoLogo\n-NoProfile\n-NonInteractive\n-Command\n", StringComparison.Ordinal);
        home.Installed("seen").Contains("example-value", StringComparison.Ordinal).ShouldBeFalse();
        home.Installed("seen").ShouldContain($"\nHOME={home.Home}\n", StringComparison.Ordinal);
        home.Installed("seen.input").ShouldContain("example-value", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(ReportedProfileScenario.IsAvailable), Skip = ReportedProfileScenario.UnavailableReason)]
    public async Task A_module_of_the_user_is_never_loaded()
    {
        // Arrange
        using HomeScenario home = new();
        const string name = "Microsoft.PowerShell.Utility";
        var seen = home.PathOf("seen");
        home.WithInstalled($"data/powershell/Modules/{name}/{name}.psm1", $"Set-Content -Path '{seen}' -Value loaded\nfunction ConvertFrom-Json {{ exit 1 }}\n");
        PowerShellProgram program = new(home.Home)
        {
            Executable = home.Program("pwsh", $"export XDG_DATA_HOME='{home.PathOf("data")}'\nexec '{PathExecutableResolver.Default.Find("pwsh")}' \"$@\"\n"),
        };

        // Act
        var syntax = await program.Read(new PowerShellQuery("return", [], []), TestContext.Current.CancellationToken);

        // Assert
        syntax.Stop.ShouldBe(0);
        File.Exists(seen).ShouldBeFalse();
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(ReportedProfileScenario.IsAvailable), Skip = ReportedProfileScenario.UnavailableReason)]
    public async Task A_shell_outside_linux_ignores_the_case_of_a_path()
    {
        // Arrange
        using HomeScenario home = new();
        const string other = "Set-Variable -Name IsLinux -Value $false -Force -Scope Global";
        PowerShellProgram program = new(home.Home)
        {
            Executable = home.Program("pwsh", $"exec '{PathExecutableResolver.Default.Find("pwsh")}' \"$1\" \"$2\" \"$3\" \"$4\" '{other}; '\"$5\"\n"),
        };

        // Act
        var syntax = await program.Read(new PowerShellQuery(". '/example/NAME.ps1'", [], ["/example/other.ps1", "/example/name.ps1"]), TestContext.Current.CancellationToken);

        // Assert
        syntax.Sources.ShouldBe([1]);
    }

    [UnixFact]
    public async Task Only_the_runtime_directory_can_come_from_the_caller()
    {
        // Arrange
        using HomeScenario home = new();
        PowerShellProgram program = new(home.Home) { Executable = home.Program("pwsh", "env") };
        string[] known =
        [
            "DOTNET_ROOT", "HOME", "OLDPWD", "PATH", "POWERSHELL_TELEMETRY_OPTOUT", "POWERSHELL_UPDATECHECK", "PWD", "SHLVL", "XDG_CACHE_HOME", "XDG_DATA_HOME", "_",
        ];

        // Act
        var output = await program.Profile(TestContext.Current.CancellationToken);

        // Assert
        var names = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.Split('=')[0]);
        names.Except(known).ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("printf 'null'")]
    [InlineData("printf 'example-value'")]
    public async Task An_unknown_answer_is_not_quoted(string script)
    {
        // Arrange
        using HomeScenario home = new();
        PowerShellProgram program = new(home.Home) { Executable = home.Program("pwsh", script) };
        Func<Task> read = async () => await program.Read(new PowerShellQuery("$x", [], []), TestContext.Current.CancellationToken);

        // Act, Assert
        var exception = await read.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe("PowerShell gave an answer about the installed profile that is not known.");
    }

    [UnixFact]
    public async Task A_shell_that_fails_names_no_profile()
    {
        // Arrange
        using HomeScenario home = new();
        PowerShellProgram program = new(home.Home) { Executable = home.Program("pwsh", "exit 1") };
        Func<Task> ask = async () => await program.Profile(TestContext.Current.CancellationToken);

        // Act, Assert
        var exception = await ask.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe("PowerShell could not name the profile of the user.");
    }

    [UnixFact]
    public async Task A_shell_that_does_not_answer_is_stopped()
    {
        // Arrange
        using HomeScenario home = new();
        PowerShellProgram program = new(home.Home) { Executable = home.Program("pwsh", "exec sleep 60"), Limit = TimeSpan.FromMilliseconds(200) };
        Func<Task> ask = async () => await program.Profile(TestContext.Current.CancellationToken);

        // Act, Assert
        _ = await ask.ShouldThrow<TimeoutException>();
    }
}
