namespace SharedKernel.CI.Tests.Component;

/// <summary>A shell command that writes its process ID to a file and then sleeps until something stops it.</summary>
internal static class SleepingShell
{
    /// <summary>Returns the command that writes its process ID to <paramref name="processIdPath"/> and sleeps for a minute.</summary>
    public static (string FileName, string[] Arguments) WritingItsProcessId(string processIdPath)
    {
        var bashPath = processIdPath.Replace("'", "'\\''", StringComparison.Ordinal);
        var powerShellPath = processIdPath.Replace("'", "''", StringComparison.Ordinal);
        return TestShell.Command(
            $"echo $$ > '{bashPath}'; exec sleep 60",
            $"Set-Content -LiteralPath '{powerShellPath}' -Value $PID; Start-Sleep -Seconds 60");
    }
}
