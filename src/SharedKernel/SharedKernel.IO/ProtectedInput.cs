using System.Globalization;
using System.Security.Cryptography;

namespace SharedKernel.IO;

/// <summary>Reads a document from standard input, so that its content is never an argument, a variable, or a file.</summary>
public static class ProtectedInput
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Opens the standard input of this process, or returns <see langword="null"/> when it is a terminal.</summary>
    /// <returns>The input, which the caller disposes, or <see langword="null"/>.</returns>
    public static Stream? OpenRedirected() => Console.IsInputRedirected ? Console.OpenStandardInput() : null;

    /// <summary>Reads the document and clears the bytes afterwards.</summary>
    /// <typeparam name="T">What the document becomes.</typeparam>
    /// <param name="open">Opens standard input, or returns <see langword="null"/> for a terminal.</param>
    /// <param name="limit">The longest time that the input may take to end.</param>
    /// <param name="parse">Reads the bytes. Its messages must not quote them.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>What <paramref name="parse"/> returns.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> or <paramref name="parse"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Standard input is a terminal, is too large, does not end in time, or has no valid document.</exception>
    public static async Task<T> Read<T>(Func<Stream?> open, TimeSpan limit, Func<ReadOnlySpan<byte>, T> parse, CancellationToken ct)
    {
        var input = Open(open);
        await using (input.ConfigureAwait(false))
        {
            return await Read(input, limit, parse, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Opens standard input, for a command that has other work before it reads.</summary>
    /// <param name="open">Opens standard input, or returns <see langword="null"/> for a terminal.</param>
    /// <returns>The input, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Standard input is a terminal.</exception>
    public static Stream Open(Func<Stream?> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        return open() ?? throw new InvalidOperationException("This command reads a JSON document from standard input. Pipe it to the command.");
    }

    /// <summary>Reads the document from an open input and clears the bytes afterwards.</summary>
    /// <typeparam name="T">What the document becomes.</typeparam>
    /// <param name="input">The input, from <see cref="Open"/>.</param>
    /// <param name="limit">How long the input may take until it ends.</param>
    /// <param name="parse">Reads the bytes. Its messages must not quote them.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>What <paramref name="parse"/> returns.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="parse"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The input is too large, does not end in time, or has no valid document.</exception>
    public static async Task<T> Read<T>(Stream input, TimeSpan limit, Func<ReadOnlySpan<byte>, T> parse, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(parse);

        // WHY: One buffer that never grows or moves leaves no other copy of the input behind. Its last byte shows an input over the limit.
        var buffer = GC.AllocateUninitializedArray<byte>(MaxBytes + 1, pinned: true);
        using CancellationTokenSource abandoned = new();
        var token = abandoned.Token;
        var read = Task.Run(async () => await Fill(input, buffer, token).ConfigureAwait(false), CancellationToken.None);
        try
        {
            // WHY: A read of a pipe can neither be canceled nor end while the other program keeps the pipe open. So the read gets a thread of
            // its own, and is left behind after the limit.
            var length = await read.WaitAsync(limit, ct).ConfigureAwait(false);
            return length > MaxBytes ? throw new InvalidOperationException("Standard input is larger than 1 MiB.") : parse(buffer.AsSpan(0, length));
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Standard input did not end within {limit.TotalSeconds} seconds."));
        }
        finally
        {
            await abandoned.CancelAsync().ConfigureAwait(false);

            // WHY: A read that was left behind can still fill the buffer once more, before or after the line that clears it here. Attached in
            // every case, the continuation clears it after that read, whenever it ends.
            _ = read.ContinueWith(_ => CryptographicOperations.ZeroMemory(buffer), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    /// <summary>Fills the buffer until the input ends or the buffer is full, and stops after the read during which it was abandoned.</summary>
    private static async Task<int> Fill(Stream input, Memory<byte> buffer, CancellationToken ct)
    {
        var length = 0;
        int count;
        while (length < buffer.Length && (count = await input.ReadAsync(buffer[length..], ct).ConfigureAwait(false)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            length += count;
        }

        return length;
    }
}
