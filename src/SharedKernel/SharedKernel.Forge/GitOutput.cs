namespace SharedKernel.Forge;

/// <summary>What a <c>git</c> call wrote and how it exited.</summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Output">Standard output, trimmed.</param>
/// <param name="Error">Standard error, trimmed.</param>
internal sealed record GitOutput(int ExitCode, string Output, string Error)
{
    /// <summary>Gets the last non-empty lines of both streams as one line, for a message.</summary>
    public string Tail
    {
        get
        {
            var lines = (Output + "\n" + Error).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return string.Join(" / ", lines.TakeLast(6).Select(static line => line.Length > 120 ? line[..120] : line));
        }
    }
}
