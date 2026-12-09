using System.Security.Cryptography;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Inventory.Tool;

/// <summary>Holds the selected site's decrypted scalar values only for the explicit apply operation.</summary>
internal sealed class ServicePasswords : IDisposable
{
    private readonly Dictionary<string, SecretBytes> values = new(StringComparer.Ordinal);

    /// <summary>Resolves each distinct database variable from the verified encrypted snapshot.</summary>
    internal static async Task<Result<ServicePasswords>> Read(IEnumerable<PostgresService> databases, string root, string identityPath, CancellationToken token)
    {
        var identity = AgeIdentityRef.Create(identityPath);
        var executable = PathExecutableResolver.Default.Find("sops");
        if (identity.IsFailure || executable is null)
        {
            return Result.Error<ServicePasswords>("Apply requires an available SOPS executable and an age identity file.");
        }

        var sops = new ProcessSopsTool(new SystemToolRunner(), executable);
        return await Read(databases, (reference, ct) => sops.DecryptValue(root, reference, identity.Value, ct), token).ConfigureAwait(false);
    }

    /// <summary>Validates decrypted scalar bytes before they can enter the native dotenv channel.</summary>
    internal static async Task<Result<ServicePasswords>> Read(IEnumerable<PostgresService> databases, Func<SecretRef, CancellationToken, Task<Result<SecretBytes>>> decrypt, CancellationToken token)
    {
        ServicePasswords? passwords = new();
        try
        {
            foreach (var db in databases)
            {
                var value = await decrypt(SecretRef.Create(db.PasswordSecret).Value, token).ConfigureAwait(false);
                if (value.IsFailure)
                {
                    return Result.Error<ServicePasswords>("A declared database credential could not be decrypted.");
                }

                passwords.values.Add(db.ComposePasswordVariable, value.Value);
                if (!Valid(value.Value))
                {
                    return Result.Error<ServicePasswords>("A database password must be a nonempty UTF-8 scalar with supported control characters.");
                }
            }

            var result = Result.Ok(passwords);
            passwords = null;
            return result;
        }
        finally
        {
            passwords?.Dispose();
        }
    }

    /// <summary>Copies one password into caller-owned memory for a single authentication probe.</summary>
    internal byte[] ForDatabase(PostgresService database) => values[database.ComposePasswordVariable].AsSpan().ToArray();

    /// <summary>Frames the exact Compose bytes followed by a double-quoted native dotenv stream.</summary>
    internal byte[] Frame(ReadOnlySpan<byte> compose)
    {
        var size = compose.Length + values.Sum(static pair => Encoding.ASCII.GetByteCount(pair.Key) + 4 + pair.Value.Length * 2);
        var result = GC.AllocateUninitializedArray<byte>(size, pinned: true);
        compose.CopyTo(result);
        var offset = compose.Length;
        foreach (var (name, value) in values)
        {
            offset += Encoding.ASCII.GetBytes(name, result.AsSpan(offset));
            result[offset++] = (byte)'=';
            result[offset++] = (byte)'"';
            offset += Escape(value.AsSpan(), result.AsSpan(offset));
            result[offset++] = (byte)'"';
            result[offset++] = (byte)'\n';
        }

        if (offset == result.Length)
        {
            return result;
        }

        var exact = GC.AllocateUninitializedArray<byte>(offset, pinned: true);
        result.AsSpan(0, offset).CopyTo(exact);
        CryptographicOperations.ZeroMemory(result);
        return exact;
    }

    /// <summary>Escapes arbitrary password punctuation and the supported control characters for native Compose.</summary>
    internal static int Escape(ReadOnlySpan<byte> value, Span<byte> destination)
    {
        var offset = 0;
        foreach (var b in value)
        {
            if (b is (byte)'$' or (byte)'\\' or (byte)'"' or (byte)'\r' or (byte)'\n' or (byte)'\t')
            {
                destination[offset++] = b == '$' ? (byte)'$' : (byte)'\\';
            }

            destination[offset++] = b switch { (byte)'\n' => (byte)'n', (byte)'\r' => (byte)'r', (byte)'\t' => (byte)'t', _ => b };
        }

        return offset;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var value in values.Values)
        {
            value.Dispose();
        }
    }

    private static bool Valid(SecretBytes secret)
    {
        var value = secret.AsSpan();
        if (value.Length is 0 or > 65_536)
        {
            return false;
        }

        try
        {
            _ = new UTF8Encoding(false, true).GetCharCount(value);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        foreach (var b in value)
        {
            if (b is (< 32 and not ((byte)'\r' or (byte)'\n' or (byte)'\t')) or 127)
            {
                return false;
            }
        }

        return true;
    }
}
