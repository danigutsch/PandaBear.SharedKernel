using SharedKernel.Testing;

namespace SharedKernel.Vault.Keeper.Tests.Unit;

/// <summary>A Keeper zip export on disk in a temporary directory that the scenario deletes.</summary>
internal sealed class KeeperZipScenario : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    private KeeperZipScenario(string fileName, params (string Path, byte[] Content)[] entries)
    {
        Path = System.IO.Path.Combine(directory.Path, fileName);
        File.WriteAllBytes(Path, TestZip.Create(entries));
    }

    /// <summary>Gets the path of the zip file.</summary>
    public string Path { get; }

    /// <summary>Creates keeper.zip with the export of <see cref="KeeperTestData.CommanderZipExport"/> and <paramref name="entries"/>.</summary>
    /// <param name="entries">The entries that follow export.json.</param>
    public static KeeperZipScenario Commander(params (string Path, byte[] Content)[] entries) =>
        new("keeper.zip", [("export.json", TestZip.Utf8(KeeperTestData.CommanderZipExport())), .. entries]);

    /// <summary>Creates other.zip, which holds a data.json and no export.json.</summary>
    public static KeeperZipScenario WithoutExportJson() => new("other.zip", ("data.json", TestZip.Utf8("{}")));

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();
}
