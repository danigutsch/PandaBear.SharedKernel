using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Creates the stable payload identifiers of a profile: UUID version 5 in the DNS namespace, written in upper case, as Apple tooling and the legacy generator write them.</summary>
internal static class NameBasedUuid
{
    private static readonly byte[] DnsNamespace = [0x6B, 0xA7, 0xB8, 0x10, 0x9D, 0xAD, 0x11, 0xD1, 0x80, 0xB4, 0x00, 0xC0, 0x4F, 0xD4, 0x30, 0xC8];

    /// <summary>Creates the identifier of <paramref name="name"/>.</summary>
    /// <param name="name">The identifier text, such as a reverse-DNS payload identifier.</param>
    /// <returns>The identifier in upper case with hyphens.</returns>
    internal static string Create(string name)
    {
        var input = new byte[16 + Encoding.UTF8.GetByteCount(name)];
        DnsNamespace.CopyTo(input, 0);
        Encoding.UTF8.GetBytes(name, input.AsSpan(16));
        var hash = ManagedSha1.Hash(input);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        var hex = Convert.ToHexString(hash.AsSpan(0, 16));
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }
}
