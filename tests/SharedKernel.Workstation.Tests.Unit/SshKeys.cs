using System.Buffers.Binary;
using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Makes synthetic public keys. No private key exists for them.</summary>
internal static class SshKeys
{
    /// <summary>Returns the Base64 text of an ed25519 public key whose last byte is <paramref name="last"/>.</summary>
    public static string Ed25519(byte last)
    {
        var wire = new byte[51];
        BinaryPrimitives.WriteInt32BigEndian(wire, 11);
        "ssh-ed25519"u8.CopyTo(wire.AsSpan(4));
        BinaryPrimitives.WriteInt32BigEndian(wire.AsSpan(15), 32);
        wire[^1] = last;
        return Convert.ToBase64String(wire);
    }

    /// <summary>Returns the Base64 text of a type and of fields of zeros with the given lengths, each after its length.</summary>
    public static string OfFields(string type, IEnumerable<int> lengths)
    {
        using MemoryStream wire = new();
        var length = new byte[sizeof(int)];
        foreach (var field in lengths.Select(static count => new byte[count]).Prepend(Encoding.ASCII.GetBytes(type)))
        {
            BinaryPrimitives.WriteInt32BigEndian(length, field.Length);
            wire.Write(length);
            wire.Write(field);
        }

        return Convert.ToBase64String(wire.ToArray());
    }
}
