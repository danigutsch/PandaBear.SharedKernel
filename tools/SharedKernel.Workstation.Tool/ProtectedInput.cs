using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>Reads a document from standard input, so that its content is never an argument, a variable, or a file.</summary>
internal static class ProtectedInput
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Reads the document and clears the bytes afterwards.</summary>
    /// <param name="host">The host.</param>
    /// <param name="parse">Reads the bytes. Its messages must not quote them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">Standard input is a terminal, is too large, or has no valid document.</exception>
    public static async Task<T> Read<T>(WorkstationHost host, Func<ReadOnlySpan<byte>, T> parse, CancellationToken cancellationToken)
    {
        var input = host.OpenInput() ?? throw new InvalidOperationException("This command reads a JSON document from standard input. Pipe it to the command.");
        await using (input.ConfigureAwait(false))
        {
            var content = await BoundedReader.ReadToEnd(input, MaxBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Standard input is larger than 1 MiB.");
            try
            {
                return parse(content);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(content);
            }
        }
    }
}
