using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>Writes lines with control characters escaped, so file names and tool messages cannot steer a terminal or forge a log line.</summary>
internal static class EscapedOutput
{
    /// <summary>Writes <paramref name="text"/> with control characters escaped, then a line end.</summary>
    public static async Task Line(TextWriter writer, string text, CancellationToken cancellationToken) =>
        await writer.WriteLineAsync(ControlCharacters.Escape(text).AsMemory(), cancellationToken).ConfigureAwait(false);

    /// <summary>Writes each diagnostic line with control characters escaped and returns the command failure code.</summary>
    internal static async Task<int> Failure(TextWriter writer, string diagnostic, CancellationToken cancellationToken)
    {
        foreach (var line in ControlCharacters.EscapeLines(diagnostic))
        {
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        return ToolExitCodes.NoResult;
    }
}
