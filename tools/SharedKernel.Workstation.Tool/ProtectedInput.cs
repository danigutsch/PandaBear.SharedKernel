using System.Globalization;
using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>Reads a document from standard input, so that its content is never an argument, a variable, or a file.</summary>
internal static class ProtectedInput
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Reads the document and clears the bytes afterwards.</summary>
    /// <param name="open">Opens standard input, or returns <see langword="null"/> for a terminal.</param>
    /// <param name="limit">The longest time that the input may take to end.</param>
    /// <param name="parse">Reads the bytes. Its messages must not quote them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">Standard input is a terminal, is too large, does not end in time, or has no valid document.</exception>
    public static async Task<T> Read<T>(Func<Stream?> open, TimeSpan limit, Func<ReadOnlySpan<byte>, T> parse, CancellationToken cancellationToken)
    {
        var input = open() ?? throw new InvalidOperationException("This command reads a JSON document from standard input. Pipe it to the command.");
        await using (input.ConfigureAwait(false))
        {
            var bytes = await Bytes(input, limit, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Standard input is larger than 1 MiB.");
            try
            {
                return parse(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
    }

    // WHY: A read of a pipe can neither be canceled nor end while the other program keeps the pipe open. So the read gets a thread of its
    // own, and is left behind after the limit.
    private static async Task<byte[]?> Bytes(Stream input, TimeSpan limit, CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(async () => await BoundedReader.ReadToEnd(input, MaxBytes, cancellationToken).ConfigureAwait(false), cancellationToken)
                .WaitAsync(limit, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Standard input did not end within {limit.TotalSeconds} seconds."));
        }
    }
}
