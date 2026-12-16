using System.ComponentModel;
using System.Diagnostics;

namespace SharedKernel.Testing;

/// <summary>
/// Runs a PowerShell script file under <c>pwsh</c> while the script believes it runs on a chosen operating system, so the Windows
/// branch of a script that decides on <c>$IsWindows</c>, <c>$IsLinux</c> or <c>$IsMacOS</c> runs on a Linux host. It also reports
/// whether <c>pwsh</c> is available, for xUnit <c>SkipUnless</c> conditions.
/// </summary>
/// <remarks>
/// <para>
/// The emulation replaces the three automatic variables for the lifetime of one <c>pwsh</c> process; it fakes the platform
/// decision and nothing else. It does not change <c>$PSVersionTable.Platform</c>, <c>$PSVersionTable.OS</c>, <c>$env:OS</c>,
/// path separators, the results of <c>Join-Path</c> or <c>[System.IO.Path]</c> (they follow the real host), file locking,
/// file permissions, case sensitivity, the registry, Win32 and COM, Windows PowerShell 5.1, console control, or the presence of
/// Windows-only cmdlets and programs. Code that depends on any of them still needs a Windows host: guard the test with
/// <see cref="PlatformProbes.IsWindows"/> and its skip reason <see cref="PlatformProbes.NotWindowsReason"/>, and run it on a
/// Windows CI job.
/// </para>
/// <para>
/// Inside <c>pwsh</c> the three variables are read-only and all-scope. <c>Set-Variable -Force -Scope Global</c> overwrites the
/// value without removing either option, so every scope sees the new value, whereas <c>$global:IsWindows = $true</c> fails with a
/// read-only error. <see cref="CreatePrelude"/> sets all three so that exactly one is true.
/// </para>
/// </remarks>
public static class PowerShell
{
    /// <summary>The name of the PowerShell 7 executable that the arguments of <see cref="CreateScriptArguments"/> are for.</summary>
    public const string Executable = "pwsh";

    /// <summary>The <see cref="HostCapabilities"/> name of <see cref="IsAvailable"/>.</summary>
    public const string Capability = "powershell";

    /// <summary>The skip reason of a test that runs <c>pwsh</c> when PowerShell 7.4 or later is missing.</summary>
    public const string UnavailableReason = "PowerShell 7.4 or later (pwsh) is not available.";

    private const string RunScriptCommand =
        "$ErrorActionPreference = 'Stop'; $script = $args[0]; $rest = @($args | Select-Object -Skip 1); & $script @rest; exit [int]$LASTEXITCODE";

    private static readonly Lazy<bool> Found = new(Probe);

    /// <summary>
    /// Gets a value indicating whether <c>pwsh</c> starts and supports <c>-CommandWithArgs</c> (PowerShell 7.4 or later), which
    /// <see cref="CreateScriptArguments"/> uses. The answer is computed once per process.
    /// </summary>
    /// <exception cref="InvalidOperationException"><c>pwsh</c> is missing and the run requires <see cref="Capability"/>.</exception>
    public static bool IsAvailable => HostCapabilities.Require(Capability, Found.Value, UnavailableReason);

    /// <summary>
    /// Creates the PowerShell statements that make the automatic variables <c>$IsWindows</c>, <c>$IsLinux</c> and <c>$IsMacOS</c>
    /// report <paramref name="platform"/>, with exactly one of them true. See the remarks of <see cref="PowerShell"/> for what the
    /// emulation does not change.
    /// </summary>
    /// <param name="platform">The platform the script is to see.</param>
    /// <returns>The statements, which a command can run before the script.</returns>
    /// <exception cref="InvalidEnumArgumentException"><paramref name="platform"/> is not a defined value.</exception>
    public static string CreatePrelude(PowerShellPlatform platform)
    {
        if (!Enum.IsDefined(platform))
        {
            throw new InvalidEnumArgumentException(nameof(platform), (int)platform, typeof(PowerShellPlatform));
        }

        return string.Join(
            "; ",
            Variable("IsWindows", platform == PowerShellPlatform.Windows),
            Variable("IsLinux", platform == PowerShellPlatform.Linux),
            Variable("IsMacOS", platform == PowerShellPlatform.MacOS));

        static string Variable(string name, bool value) =>
            $"Set-Variable -Name {name} -Value ${(value ? "true" : "false")} -Force -Scope Global";
    }

    /// <summary>
    /// Creates the arguments of <c>pwsh</c> that run the script file <paramref name="scriptPath"/> with <paramref name="arguments"/>
    /// while the script sees <paramref name="platform"/>. The command text is a constant: the script path and the arguments travel
    /// as separate process arguments (<c>-CommandWithArgs</c>), so no quoting or escaping of them is needed and none can go wrong.
    /// </summary>
    /// <remarks>
    /// The arguments bind as on a command line: a value that starts with <c>-</c> followed by a letter can bind as a parameter name.
    /// The exit code of the process is the exit code of the script (<c>exit N</c>); an unhandled error in the script makes it
    /// non-zero. The script's last native command can leave a stale exit code when the script ends without <c>exit</c>.
    /// </remarks>
    /// <param name="platform">The platform the script is to see.</param>
    /// <param name="scriptPath">The fully qualified path of the script file, which is not searched for as a command name.</param>
    /// <param name="arguments">The arguments of the script; each stays one argument whatever it contains.</param>
    /// <returns>The argument list for a process start, such as <see cref="ProcessStartInfo.ArgumentList"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scriptPath"/> or <paramref name="arguments"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="scriptPath"/> is empty, white space or not fully qualified, or an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidEnumArgumentException"><paramref name="platform"/> is not a defined value.</exception>
    public static IReadOnlyList<string> CreateScriptArguments(PowerShellPlatform platform, string scriptPath, IEnumerable<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptPath);
        ArgumentNullException.ThrowIfNull(arguments);
        if (!Path.IsPathFullyQualified(scriptPath))
        {
            throw new ArgumentException("The script path must be fully qualified.", nameof(scriptPath));
        }

        List<string> result =
        [
            "-NoLogo",
            "-NoProfile",
            "-NonInteractive",
            "-CommandWithArgs",
            CreatePrelude(platform) + "; " + RunScriptCommand,
            scriptPath,
        ];
        foreach (var argument in arguments)
        {
            result.Add(argument ?? throw new ArgumentException("An argument is null.", nameof(arguments)));
        }

        return result;
    }

    private static bool Probe()
    {
        var startInfo = new ProcessStartInfo(Executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in (string[])["-NoLogo", "-NoProfile", "-NonInteractive", "-CommandWithArgs", "exit 0"])
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            if (process.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                return process.ExitCode == 0;
            }

            process.Kill(entireProcessTree: true);
            return false;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
