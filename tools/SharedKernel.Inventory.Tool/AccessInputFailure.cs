using System.CommandLine;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reports an input that cannot be trusted: the diagnostic names what is wrong with it, never a path or a value.</summary>
internal static class AccessInputFailure
{
    /// <summary>Returns whether the exception is one that reading or reading back an input can raise.</summary>
    internal static bool Handles(Exception exception)
        => exception is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException;

    /// <summary>Writes the diagnostic and returns the exit code 1.</summary>
    /// <param name="io">The streams of the invocation.</param>
    /// <param name="what">What was being read, as <c>access policy declaration</c>.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="ct">Cancels the write.</param>
    internal static async Task<int> Report(InvocationConfiguration io, string what, Exception exception, CancellationToken ct)
    {
        var detail = exception is FormatException || (exception is IOException && exception.Message.StartsWith("The file ", StringComparison.Ordinal)) ? exception.Message : "The file cannot be read.";
        await io.Error.WriteLineAsync($"Invalid {what}: {detail}".AsMemory(), ct).ConfigureAwait(false);
        return 1;
    }
}
