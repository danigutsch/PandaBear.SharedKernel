namespace SharedKernel.Testing.Tests;

/// <summary>Writes and runs the scripts of the <see cref="PowerShell"/> tests.</summary>
internal static class PowerShellScripts
{
    private const string ReportScript = """
        param([string]$Value = '', [int]$ExitWith = 0)
        $branch = if ($IsWindows) { 'windows' } elseif ($IsMacOS) { 'macos' } elseif ($IsLinux) { 'linux' } else { 'none' }
        $count = @($IsWindows, $IsLinux, $IsMacOS).Where({ $_ }).Count
        "$branch|$count|$Value"
        exit $ExitWith
        """;

    /// <summary>Writes a script that prints the branch it takes, the number of true platform flags and its <c>Value</c> argument.</summary>
    internal static async Task<string> WriteReport(TemporaryDirectory directory, CancellationToken cancellationToken)
    {
        var script = Path.Combine(directory.Path, "report.ps1");
        await File.WriteAllTextAsync(script, ReportScript, cancellationToken);
        return script;
    }

    /// <summary>Runs <paramref name="script"/> under <c>pwsh</c> as <paramref name="platform"/>.</summary>
    internal static async Task<TestProcessResult> Run(
        PowerShellPlatform platform,
        string script,
        string[] arguments,
        TemporaryDirectory directory,
        CancellationToken cancellationToken) =>
        await TestProcess.Run(
            PowerShell.Executable,
            directory.Path,
            PowerShell.CreateScriptArguments(platform, script, arguments),
            cancellationToken);
}
