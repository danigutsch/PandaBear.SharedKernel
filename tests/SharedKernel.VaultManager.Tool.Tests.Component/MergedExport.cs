using SharedKernel.Vault.Bitwarden;
using SharedKernel.Vault.Model;

namespace SharedKernel.VaultManager.Tool.Tests.Component;

/// <summary>Assertions on the plaintext export a merge wrote.</summary>
internal static class MergedExport
{
    /// <summary>Verifies that the export at <paramref name="path"/> holds exactly one item and returns it.</summary>
    public static VaultItem ShouldHaveSingleItem(string path) =>
        BitwardenJsonReader.Read(File.ReadAllText(path), "merged.json").Items.ShouldHaveSingleItem();
}
