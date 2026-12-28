using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Secrets;

/// <summary>Turns the bytes of a value into the text that a variable of a program can hold.</summary>
internal static class RunValue
{
    private const int MaxBytes = 64 * 1024;
    private const int LongestLineEnd = 2;
    private const string Input = "The value from standard input";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads a value from an input to its end and removes one line end after it. The bytes are cleared, also when the value is refused.</summary>
    /// <exception cref="InvalidOperationException">The value is not text that a variable can hold.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled, also while the input did not end.</exception>
    public static async Task<string> Read(Func<Stream> open, CancellationToken cancellationToken) =>

        // WHY: A read of a pipe blocks its thread and cannot be canceled. The abandoned read still clears its bytes when it ends.
        await Task.Run(async () => await ReadToEnd(open, cancellationToken).ConfigureAwait(false), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Decodes a value, which <paramref name="subject"/> names in a refusal.</summary>
    /// <exception cref="InvalidOperationException">The value is empty, too long, not UTF-8, or holds a null character.</exception>
    public static string Text(ReadOnlySpan<byte> value, string subject)
    {
        try
        {
            var text = value.Length is > 0 and <= MaxBytes ? StrictUtf8.GetString(value) : string.Empty;
            return text.Length > 0 && !text.Contains('\0', StringComparison.Ordinal) ? text : throw new InvalidOperationException(OutOfRange(subject));
        }
        catch (DecoderFallbackException)
        {
            // WHY: The exception holds the bytes that could not be decoded.
            throw new InvalidOperationException($"{subject} is not UTF-8 text.");
        }
    }

    /// <summary>Decodes a value from an input without one line end after it and clears <paramref name="bytes"/>, also when the value is refused.</summary>
    /// <exception cref="InvalidOperationException">The value is not text that a variable can hold.</exception>
    public static string Take(byte[] bytes)
    {
        try
        {
            return Text(WithoutLineEnd(bytes), Input);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static async Task<string> ReadToEnd(Func<Stream> open, CancellationToken cancellationToken) =>
        Take(await PlaintextInput.Read(open(), MaxBytes + LongestLineEnd, OutOfRange(Input), cancellationToken).ConfigureAwait(false));

    private static ReadOnlySpan<byte> WithoutLineEnd(ReadOnlySpan<byte> bytes) =>
        bytes.EndsWith("\r\n"u8) ? bytes[..^2] : bytes.EndsWith("\n"u8) ? bytes[..^1] : bytes;

    private static string OutOfRange(string subject) => $"{subject} must be text of 1 byte to 64 KiB without null characters.";
}
