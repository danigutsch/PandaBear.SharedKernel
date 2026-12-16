using System.ComponentModel;

namespace SharedKernel.Testing.Tests;

/// <summary>
/// Tests that <see cref="PowerShell"/> makes a script take the branch of the emulated platform on any host, passes arguments intact,
/// and rejects values it cannot pass safely.
/// </summary>
[TestScope(TestScope.Unit)]
public sealed class PowerShellTests
{
    [PowerShellTheory]
    [InlineData(PowerShellPlatform.Windows, "windows")]
    [InlineData(PowerShellPlatform.MacOS, "macos")]
    [InlineData(PowerShellPlatform.Linux, "linux")]
    public static async Task Script_takes_the_branch_of_the_emulated_platform_with_exactly_one_flag_true(PowerShellPlatform platform, string branch)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var directory = new TemporaryDirectory();
        var script = await PowerShellScripts.WriteReport(directory, ct);

        // Act
        var result = await PowerShellScripts.Run(platform, script, [], directory, ct);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.Trim().ShouldBe($"{branch}|1|", "the other two flags must be false");
    }

    [PowerShellFact]
    public static async Task Script_argument_with_spaces_quotes_and_shell_characters_arrives_intact()
    {
        // Arrange
        const string value = "it's a \"quoted\" value; $env:PATH `n | & (calc) %PATH%";
        var ct = TestContext.Current.CancellationToken;
        using var directory = new TemporaryDirectory();
        var script = await PowerShellScripts.WriteReport(directory, ct);

        // Act
        var result = await PowerShellScripts.Run(PowerShellPlatform.Windows, script, ["-Value", value], directory, ct);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.Trim().ShouldBe($"windows|1|{value}");
    }

    [PowerShellFact]
    public static async Task Process_exit_code_is_the_exit_code_of_the_script()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var directory = new TemporaryDirectory();
        var script = await PowerShellScripts.WriteReport(directory, ct);

        // Act
        var result = await PowerShellScripts.Run(PowerShellPlatform.Linux, script, ["-ExitWith", "7"], directory, ct);

        // Assert
        result.ExitCode.ShouldBe(7);
    }

    [PowerShellFact]
    public static async Task Unhandled_script_error_fails_the_process()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var directory = new TemporaryDirectory();
        var script = Path.Combine(directory.Path, "fail.ps1");
        await File.WriteAllTextAsync(script, "throw 'boom'\n", ct);

        // Act
        var result = await PowerShellScripts.Run(PowerShellPlatform.Windows, script, [], directory, ct);

        // Assert
        result.ExitCode.ShouldNotBe(0);
    }

    [Theory]
    [InlineData(PowerShellPlatform.Windows, "Set-Variable -Name IsWindows -Value $true -Force -Scope Global; Set-Variable -Name IsLinux -Value $false -Force -Scope Global; Set-Variable -Name IsMacOS -Value $false -Force -Scope Global")]
    [InlineData(PowerShellPlatform.MacOS, "Set-Variable -Name IsWindows -Value $false -Force -Scope Global; Set-Variable -Name IsLinux -Value $false -Force -Scope Global; Set-Variable -Name IsMacOS -Value $true -Force -Scope Global")]
    [InlineData(PowerShellPlatform.Linux, "Set-Variable -Name IsWindows -Value $false -Force -Scope Global; Set-Variable -Name IsLinux -Value $true -Force -Scope Global; Set-Variable -Name IsMacOS -Value $false -Force -Scope Global")]
    public static void Prelude_sets_exactly_one_platform_variable(PowerShellPlatform platform, string expected)
    {
        // Act
        var prelude = PowerShell.CreatePrelude(platform);

        // Assert
        prelude.ShouldBe(expected);
    }

    [Fact]
    public static void Arguments_keep_the_script_path_and_each_argument_as_separate_entries_after_a_constant_command()
    {
        // Arrange
        var script = Path.Combine(Path.GetTempPath(), "my script.ps1");
        string[] arguments = ["a b", "\"q\"", ""];

        // Act
        var result = PowerShell.CreateScriptArguments(PowerShellPlatform.Windows, script, arguments);
        var other = PowerShell.CreateScriptArguments(PowerShellPlatform.Windows, script, ["x"]);

        // Assert
        result.Take(4).ShouldBe(["-NoLogo", "-NoProfile", "-NonInteractive", "-CommandWithArgs"]);
        result.Skip(5).ShouldBe([script, "a b", "\"q\"", ""]);
        result[4].ShouldBe(other[4], "the command text must not depend on the script path or the arguments");
        result[4].ShouldStartWith(PowerShell.CreatePrelude(PowerShellPlatform.Windows), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public static void Undefined_platform_throws(int value)
    {
        // Arrange
        var platform = (PowerShellPlatform)value;
        var script = Path.Combine(Path.GetTempPath(), "script.ps1");

        // Act
        var prelude = new Action(() => PowerShell.CreatePrelude(platform)).ShouldThrow<InvalidEnumArgumentException>();
        var arguments = new Action(() => PowerShell.CreateScriptArguments(platform, script, [])).ShouldThrow<InvalidEnumArgumentException>();

        // Assert
        prelude.ParamName.ShouldBe("platform");
        arguments.ParamName.ShouldBe("platform");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("script.ps1")]
    [InlineData("./script.ps1")]
    public static void Script_path_that_is_blank_or_not_fully_qualified_throws(string path)
    {
        // Act
        var exception = new Action(() => PowerShell.CreateScriptArguments(PowerShellPlatform.Linux, path, [])).ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("scriptPath");
    }

    [Fact]
    public static void Null_script_path_and_null_arguments_throw()
    {
        // Arrange
        var script = Path.Combine(Path.GetTempPath(), "script.ps1");

        // Act
        var path = new Action(() => PowerShell.CreateScriptArguments(PowerShellPlatform.Linux, null!, [])).ShouldThrow<ArgumentNullException>();
        var arguments = new Action(() => PowerShell.CreateScriptArguments(PowerShellPlatform.Linux, script, null!)).ShouldThrow<ArgumentNullException>();
        var element = new Action(() => PowerShell.CreateScriptArguments(PowerShellPlatform.Linux, script, [null!])).ShouldThrow<ArgumentException>();

        // Assert
        path.ParamName.ShouldBe("scriptPath");
        arguments.ParamName.ShouldBe("arguments");
        element.ParamName.ShouldBe("arguments");
    }
}
