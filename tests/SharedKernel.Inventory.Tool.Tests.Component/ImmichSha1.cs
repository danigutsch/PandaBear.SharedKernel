using System.Security.Cryptography;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Computes the SHA-1 checksum under which Immich recognizes a file, independently of the tool's own code.</summary>
internal static class ImmichSha1
{
    /// <summary>Returns the lower-case hexadecimal SHA-1 of the bytes.</summary>
    internal static string Of(byte[] bytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        hash.AppendData(bytes);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
