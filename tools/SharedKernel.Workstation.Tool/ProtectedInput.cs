using System.Globalization;
using System.Security.Cryptography;

namespace SharedKernel.Workstation.Tool;

/// <summary>Reads a document from standard input, so that its content is never an argument, a variable, or a file.</summary>
internal static class ProtectedInput
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Reads the document and clears the bytes afterwards.</summary>
    /// <param name="host">The host.</param>
    /// <param name="parse">Reads the bytes. Its messages must not quote them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">Standard input is a terminal, is too large, does not end in time, or has no valid document.</exception>
    public static async Task<T> Read<T>(ToolHost host, Func<ReadOnlySpan<byte>, T> parse, CancellationToken cancellationToken)
    {
        var input = Open(host);
        await using (input.ConfigureAwait(false))
        {
            return await Read(input, host.InputLimit, parse, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Opens standard input, for a command that has other work before it reads.</summary>
    /// <param name="host">The host.</param>
    /// <exception cref="InvalidOperationException">Standard input is a terminal.</exception>
    public static Stream Open(ToolHost host) =>
        host.OpenInput() ?? throw new InvalidOperationException("This command reads a JSON document from standard input. Pipe it to the command.");

    /// <summary>Reads the document from an open input and clears the bytes afterwards.</summary>
    /// <param name="input">The input, from <see cref="Open"/>.</param>
    /// <param name="limit">How long the input may take until it ends.</param>
    /// <param name="parse">Reads the bytes. Its messages must not quote them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The input is too large, does not end in time, or has no valid document.</exception>
    public static async Task<T> Read<T>(Stream input, TimeSpan limit, Func<ReadOnlySpan<byte>, T> parse, CancellationToken cancellationToken)
    {
        // WHY: One buffer that never grows or moves leaves no other copy of the input behind. Its last byte shows an input over the limit.
        var buffer = GC.AllocateUninitializedArray<byte>(MaxBytes + 1, pinned: true);
        var read = Task.Run(
            async () => await input.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false),
            CancellationToken.None);
        try
        {
            // WHY: A read of a pipe can neither be canceled nor end while the other program keeps the pipe open. So the read gets a thread of
            // its own, and is left behind after the limit.
            var length = await read.WaitAsync(limit, cancellationToken).ConfigureAwait(false);
            return length > MaxBytes ? throw new InvalidOperationException("Standard input is larger than 1 MiB.") : parse(buffer.AsSpan(0, length));
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Standard input did not end within {limit.TotalSeconds} seconds."));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);

            // WHY: A read that was left behind can still fill the buffer.
            _ = read.IsCompleted
                ? read
                : read.ContinueWith(_ => CryptographicOperations.ZeroMemory(buffer), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }
}
