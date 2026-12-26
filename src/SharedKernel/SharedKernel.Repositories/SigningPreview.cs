using SharedKernel.InputNormalization;

namespace SharedKernel.Repositories;

/// <summary>Writes what a run signs, so that text from commits cannot pass for the output of the command.</summary>
internal static class SigningPreview
{
    /// <summary>What every line starts with that the command did not write itself.</summary>
    public const string QuoteMarker = "  | ";

    /// <summary>Writes the summary, one line for each detail, the quoted message and the summary again.</summary>
    /// <param name="output">Receives the lines, with control characters escaped.</param>
    /// <param name="summary">What the run does, in one line.</param>
    /// <param name="details">The labels and values that the signature or the push covers.</param>
    /// <param name="message">The message of the commit.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public static async Task Write(
        TextWriter output, string summary, (string Label, string Value)[] details, string message, CancellationToken cancellationToken)
    {
        var escaped = ControlCharacters.Escape(summary);
        string[] lines =
        [
            escaped,
            .. details.Select(static detail => ControlCharacters.Escape($"{detail.Label}: {detail.Value}")),
            .. ControlCharacters.EscapeLines(message).Select(static line => QuoteMarker + line),
            escaped,
        ];
        foreach (var line in lines)
        {
            await output.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }
}
