namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Shell scripts for the attached run.</summary>
internal static class AttachedShell
{
    /// <summary>Creates a request for a script that finds the standard tools.</summary>
    public static ToolRequest Request(string script, bool endsGracefully = true) =>
        new(UnixTools.Shell, ["-c", script], new Dictionary<string, string> { ["PATH"] = "/usr/bin:/bin" }) { EndsGracefully = endsGracefully };

    /// <summary>Waits until a script has written a file.</summary>
    public static async Task WaitForFile(string path)
    {
        while (!File.Exists(path))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }
}
