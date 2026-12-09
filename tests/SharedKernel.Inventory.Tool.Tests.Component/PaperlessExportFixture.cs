using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes synthetic UTF-8 native export files and computes independent SHA-256 receipts.</summary>
internal static class PaperlessExportFixture
{
    /// <summary>Writes one named fixture artifact.</summary>
    internal static async Task Write(string directory, string name, string text) => await File.WriteAllTextAsync(Path.Join(directory, name), text, TestContext.Current.CancellationToken);

    /// <summary>Hashes the exact UTF-8 bytes used to write the fixture.</summary>
    internal static string Digest(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
