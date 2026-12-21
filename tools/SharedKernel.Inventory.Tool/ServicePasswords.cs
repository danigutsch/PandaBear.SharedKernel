using System.Buffers.Text;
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

    /// <summary>Resolves each declared service parameter from the verified encrypted snapshot.</summary>
    public static async Task<Result<ServicePasswords>> Read(IEnumerable<InventoryService> services, string root, string identityPath, CancellationToken token)
    {
        if (!services.Any(service => service.Credentials.Count != 0))
        {
            return Result.Ok(new ServicePasswords());
        }

        var identity = AgeIdentityRef.Create(identityPath);
        var executable = PathExecutableResolver.Default.Find("sops");
        if (identity.IsFailure || executable is null)
        {
            return Result.Error<ServicePasswords>("Apply requires an available SOPS executable and an age identity file.");
        }

        var sops = new ProcessSopsTool(new SystemToolRunner(), executable);
        return await Read(services, async (reference, ct) => await sops.DecryptValue(root, reference, identity.Value, ct).ConfigureAwait(false), token).ConfigureAwait(false);
    }

    /// <summary>Validates decrypted scalar bytes before they can enter the native dotenv channel.</summary>
    public static async Task<Result<ServicePasswords>> Read(IEnumerable<InventoryService> services, Func<SecretRef, CancellationToken, Task<Result<SecretBytes>>> decrypt, CancellationToken token)
    {
        ServicePasswords? passwords = new();
        try
        {
            foreach (var binding in services.SelectMany(service => service.Credentials))
            {
                var value = await decrypt(SecretRef.Create(binding.Secret).Value, token).ConfigureAwait(false);
                if (value.IsFailure)
                {
                    return Result.Error<ServicePasswords>("A declared service credential could not be decrypted.");
                }

                passwords.values.Add(binding.ComposeVariable, value.Value);
                if (!Valid(value.Value))
                {
                    return Result.Error<ServicePasswords>("A service credential must be a nonempty UTF-8 scalar with supported control characters.");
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

    /// <summary>Returns the owned operator credential for readback from the declared identity origin.</summary>
    public SecretBytes OperatorToken(AuthentikService service) =>
        values[service.Identity.Bindings.Single(binding => binding.Variable == "AK_ADMIN_TOKEN").Password.ComposeVariable];

    /// <summary>Copies one password into caller-owned memory for a single authentication probe.</summary>
    public byte[] Copy(ServicePassword credential) => values[credential.ComposeVariable].AsSpan().ToArray();

    /// <summary>Builds a curl configuration carrying one HTTP basic credential over the private input pipe.</summary>
    public byte[] ForLogs(VictoriaLogsService service)
    {
        var password = values[service.Password.ComposeVariable].AsSpan();
        var userLength = Encoding.UTF8.GetByteCount(service.Username);
        var pair = GC.AllocateUninitializedArray<byte>(userLength + 1 + password.Length, pinned: true);
        try
        {
            Encoding.UTF8.GetBytes(service.Username, pair.AsSpan());
            pair[userLength] = (byte)':';
            password.CopyTo(pair.AsSpan(userLength + 1));
            ReadOnlySpan<byte> prefix = "header = \"Authorization: Basic "u8;
            var config = GC.AllocateUninitializedArray<byte>(prefix.Length + Base64.GetMaxEncodedToUtf8Length(pair.Length) + 2, pinned: true);
            prefix.CopyTo(config);
            Base64.EncodeToUtf8(pair, config.AsSpan(prefix.Length), out _, out var count);
            config[prefix.Length + count] = (byte)'"';
            config[^1] = (byte)'\n';
            return config;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pair);
        }
    }

    /// <summary>Frames the exact Compose bytes followed by a double-quoted native dotenv stream.</summary>
    public byte[] Frame(ReadOnlySpan<byte> compose, IReadOnlyList<byte[]>? assets = null)
    {
        var size = checked(compose.Length + (assets?.Sum(static bytes => bytes.Length) ?? 0)) + values.Sum(static pair => Encoding.ASCII.GetByteCount(pair.Key) + 4 + pair.Value.Length * 2);
        var result = GC.AllocateUninitializedArray<byte>(size, pinned: true);
        compose.CopyTo(result);
        var offset = compose.Length;
        foreach (var asset in assets ?? [])
        {
            asset.CopyTo(result, offset);
            offset += asset.Length;
        }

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
    public static int Escape(ReadOnlySpan<byte> value, Span<byte> destination)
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
