using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes synthetic UTF-8 native export files and computes independent SHA-256 receipts.</summary>
internal static class PaperlessExportFixture
{
    /// <summary>Writes one named fixture artifact.</summary>
    public static async Task Write(string directory, string name, string text) => await File.WriteAllTextAsync(Path.Join(directory, name), text, TestContext.Current.CancellationToken);

    /// <summary>Hashes the exact UTF-8 bytes used to write the fixture.</summary>
    public static string Digest(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>Returns the key parameters of an encrypted export with the one fault that is named, if any.</summary>
    /// <param name="fault">The name of the case.</param>
    public static JsonObject Crypto(string fault) => new()
    {
        ["__key_algo__"] = fault == "algorithm" ? "other" : "pbkdf2_sha256",
        ["__key_iters__"] = fault == "weak-key" ? 1 : 1_000_000,
        ["__key_size__"] = fault == "key-size" ? 16 : 32,
        ["__salt_hex__"] = new string(fault == "salt" ? 'x' : 'a', 32)
    };
}
