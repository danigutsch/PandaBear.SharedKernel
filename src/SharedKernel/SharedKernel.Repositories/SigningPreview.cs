namespace SharedKernel.Repositories;

/// <summary>Writes what a run signs, so that text from commits cannot pass for the output of the command.</summary>
internal static class SigningPreview
{
    /// <summary>What every line starts with that the command did not write itself.</summary>
    public const string QuoteMarker = "  | ";

    /// <summary>Writes that a commit needs no signature, and which one it is, because it can be another one than the reviewed one.</summary>
    public static async Task WriteSigned(TextWriter output, string branch, string commit, CancellationToken cancellationToken) =>
        await output.WriteLineAsync($"Nothing to sign: {SigningRefusal.Escape(branch)} is at {commit}, which has your signature.".AsMemory(), cancellationToken).ConfigureAwait(false);

    /// <summary>Writes the summary, one line for each detail, the quoted message and the summary again.</summary>
    /// <param name="output">Receives the lines, with backslashes and control characters escaped.</param>
    /// <param name="summary">What the run does, in one line.</param>
    /// <param name="details">The labels and values that the signature or the push covers.</param>
    /// <param name="message">The message of the commit.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public static async Task Write(
        TextWriter output, string summary, (string Label, string Value)[] details, string message, CancellationToken cancellationToken)
    {
        var escaped = SigningRefusal.Escape(summary);
        string[] lines =
        [
            escaped,
            .. details.Select(static detail => SigningRefusal.Escape($"{detail.Label}: {detail.Value}")),
            .. SigningRefusal.EscapeLines(message).Select(static line => QuoteMarker + line),
            escaped,
        ];
        foreach (var line in lines)
        {
            await output.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }
}
