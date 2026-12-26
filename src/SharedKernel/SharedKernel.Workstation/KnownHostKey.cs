using System.Buffers.Binary;

namespace SharedKernel.Workstation;

/// <summary>Reads the public key of a line of <c>known_hosts</c>.</summary>
internal static class KnownHostKey
{
    private const string Ed25519 = "ssh-ed25519";

    /// <summary>Returns the canonical Base64 of a whole key of the named type, or <see langword="null"/>.</summary>
    /// <remarks>Podman skips a line whose key it cannot read, and then does not know the server.</remarks>
    public static string? Canonical(string type, string encoded) =>
        FieldsAfterType(type) is var fields and > 0
        && SshText.IsKey(type, encoded)
        && (type != Ed25519 || SshText.IsEd25519Key(encoded))
        && Decode(encoded) is { } wire
        && HasFields(wire, fields + 1)
            ? Convert.ToBase64String(wire)
            : null;

    /// <summary>Returns the bytes of a Base64 text, or <see langword="null"/>.</summary>
    public static byte[]? Decode(string encoded)
    {
        var bytes = new byte[encoded.Length];
        return Convert.TryFromBase64String(encoded, bytes, out var length) ? bytes[..length] : null;
    }

    /// <summary>Returns the number of fields that follow the type in a key, or 0 for an unknown type.</summary>
    private static int FieldsAfterType(string type) => type switch
    {
        Ed25519 => 1,
        "ssh-rsa" or "ecdsa-sha2-nistp256" or "ecdsa-sha2-nistp384" or "ecdsa-sha2-nistp521" or "sk-ssh-ed25519@openssh.com" => 2,
        "sk-ecdsa-sha2-nistp256@openssh.com" => 3,
        _ => 0,
    };

    /// <summary>Reports whether a key consists of exactly so many fields, each after its length.</summary>
    private static bool HasFields(ReadOnlySpan<byte> wire, int count)
    {
        for (; count > 0; count--)
        {
            if (!BinaryPrimitives.TryReadInt32BigEndian(wire, out var length) || length <= 0 || length > wire.Length - sizeof(int))
            {
                return false;
            }

            wire = wire[(sizeof(int) + length)..];
        }

        return wire.IsEmpty;
    }
}
