using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Computes the digests that settings declare.</summary>
internal static class TestBytes
{
    /// <summary>Returns the lowercase hexadecimal SHA-256 of the UTF-8 form of a text.</summary>
    public static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
