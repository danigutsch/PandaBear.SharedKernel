using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads and writes length-prefixed UTF-8 JSON carrying credentials and replies only over inherited local pipes.</summary>
internal static class ApplianceControllerPipe
{
    /// <summary>Maximum UTF-8 size of one complete local or remote message.</summary>
    internal const int MaximumBytes = 16 * 1024 * 1024;

    /// <summary>Reads exactly one local controller command, returning null only at clean end-of-input.</summary>
    /// <exception cref="InvalidDataException">The command is empty, oversized or lacks a JSON object.</exception>
    internal static async Task<JsonObject?> Read(Stream input, CancellationToken ct)
    {
        var header = new byte[sizeof(int)];
        if (await input.ReadAsync(header.AsMemory(0, 1), ct).ConfigureAwait(false) == 0)
        {
            return null;
        }

        await input.ReadExactlyAsync(header.AsMemory(1), ct).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is < 1 or > MaximumBytes)
        {
            throw new InvalidDataException("Invalid controller frame size.");
        }

        var bytes = GC.AllocateUninitializedArray<byte>(length);
        try
        {
            await input.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
            return Parse(bytes);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>Parses UTF-8 JSON with duplicate member names forbidden.</summary>
    /// <exception cref="InvalidDataException">The native command or response is not a JSON object.</exception>
    internal static JsonObject Parse(ReadOnlySpan<byte> bytes)
        => JsonNode.Parse(bytes, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject
            ?? throw new InvalidDataException("Expected an appliance JSON object.");

    /// <summary>Writes and flushes one bounded reply without logging its contents.</summary>
    /// <exception cref="InvalidDataException">The encoded response exceeds the local frame limit.</exception>
    internal static async Task Write(Stream output, JsonObject message, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(message.ToJsonString());
        try
        {
            if (bytes.Length > MaximumBytes)
            {
                throw new InvalidDataException("Oversized controller reply.");
            }

            var header = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32BigEndian(header, bytes.Length);
            await output.WriteAsync(header, ct).ConfigureAwait(false);
            await output.WriteAsync(bytes, ct).ConfigureAwait(false);
            await output.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
