using System.Buffers.Binary;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>Checks texts that go into the files of SSH.</summary>
internal static class SshText
{
    private const int Ed25519WireLength = 51;

    /// <summary>
    /// Reports whether a text is one plain word: no space or line break that could start another setting, no pattern, and no <c>%</c> that
    /// SSH expands.
    /// </summary>
    public static bool IsToken(string? text) =>
        !string.IsNullOrEmpty(text) && char.IsAsciiLetterOrDigit(text[0]) && DeclarationRules.IsName(text, "._-");

    /// <summary>Reports whether a text is the Base64 of a public key of the named type, which the key repeats at its start.</summary>
    public static bool IsKey(string type, string encoded)
    {
        var wire = new byte[encoded.Length];
        return IsKeyType(type)
            && Convert.TryFromBase64String(encoded, wire, out var length)
            && length > sizeof(int) + type.Length
            && BinaryPrimitives.ReadInt32BigEndian(wire) == type.Length
            && wire.AsSpan(sizeof(int), type.Length).SequenceEqual(Encoding.ASCII.GetBytes(type));
    }

    /// <summary>Reports whether a text is the canonical Base64 of an ed25519 public key.</summary>
    public static bool IsEd25519Key(string? encoded)
    {
        Span<byte> wire = stackalloc byte[Ed25519WireLength];
        return encoded is not null
            && Convert.TryFromBase64String(encoded, wire, out var length)
            && length == wire.Length
            && encoded == Convert.ToBase64String(wire)
            && BinaryPrimitives.ReadInt32BigEndian(wire) == 11
            && wire[4..15].SequenceEqual("ssh-ed25519"u8)
            && BinaryPrimitives.ReadInt32BigEndian(wire[15..]) == 32;
    }

    private static bool IsKeyType(string text) =>
        text.StartsWith("ssh-", StringComparison.Ordinal) || text.StartsWith("ecdsa-", StringComparison.Ordinal) || text.StartsWith("sk-", StringComparison.Ordinal);
}
