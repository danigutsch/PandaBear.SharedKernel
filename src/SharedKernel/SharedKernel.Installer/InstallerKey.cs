using SharedKernel.Encodings;

namespace SharedKernel.Installer;

/// <summary>Checks an authorized Ed25519 public key before placing its canonical wire blob in an installer.</summary>
internal static class InstallerKey
{
    /// <summary>Returns the canonical Ed25519 key blob from a single-line public key.</summary>
    internal static bool TryRead(string? key, out string blob)
    {
        var fields = key?.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        blob = fields is { Length: >= 2 } ? fields[1] : string.Empty;
        return fields is { Length: >= 2 } && fields[0] == "ssh-ed25519" && !key!.Any(char.IsControl) && IsEd25519Key(blob);
    }

    private static bool IsEd25519Key(string encoded)
    {
        Span<byte> blob = stackalloc byte[51];
        return Convert.TryFromBase64String(encoded, blob, out var length)
            && length == blob.Length
            && SshKeyBlob.IsExactly("ssh-ed25519", blob)
            && string.Equals(Convert.ToBase64String(blob), encoded, StringComparison.Ordinal);
    }
}
