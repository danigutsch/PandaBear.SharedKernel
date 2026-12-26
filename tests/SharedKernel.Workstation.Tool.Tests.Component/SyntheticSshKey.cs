using System.Buffers.Binary;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Makes a public key without a private one.</summary>
internal static class SyntheticSshKey
{
    /// <summary>Returns the Base64 text of an ed25519 public key.</summary>
    public static string Create()
    {
        var wire = new byte[51];
        BinaryPrimitives.WriteInt32BigEndian(wire, 11);
        "ssh-ed25519"u8.CopyTo(wire.AsSpan(4));
        BinaryPrimitives.WriteInt32BigEndian(wire.AsSpan(15), 32);
        return Convert.ToBase64String(wire);
    }
}
