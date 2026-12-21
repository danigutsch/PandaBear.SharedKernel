using SharedKernel.Testing;
using SharedKernel.VaultManager.Tool.Tests.Component.Formats;

namespace SharedKernel.Vault.Import.Tests.Unit;

/// <summary>
/// Owns a temporary directory and writes the vault export files the detector and reader tests start from, each named for its state.
/// It reads nothing and checks nothing.
/// </summary>
internal sealed class VaultExportScenario : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Writes the named sample export, such as <c>bitwarden-protected</c>.</summary>
    /// <param name="sample">The sample name.</param>
    /// <returns>The path of the file.</returns>
    public string Sample(string sample) => FormatSamples.WriteSample(_directory.Path, sample);

    /// <summary>Writes a file with the given name and text.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="content">The text of the file.</param>
    /// <returns>The path of the file.</returns>
    public string Write(string name, string content) => FormatSamples.Write(_directory.Path, name, content);

    /// <summary>Writes a file with the given name and bytes.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="content">The bytes of the file.</param>
    /// <returns>The path of the file.</returns>
    public string Write(string name, byte[] content) => FormatSamples.Write(_directory.Path, name, content);

    /// <summary>Creates a directory that is named like an export file.</summary>
    /// <returns>The path of the directory.</returns>
    public string DirectoryNamedExport() => Directory.CreateDirectory(Path.Combine(_directory.Path, "export.json")).FullName;

    /// <summary>Creates a sparse file that is one byte over the reader's input cap.</summary>
    /// <returns>The path of the file.</returns>
    public string FileOverTheInputCap()
    {
        var path = Path.Combine(_directory.Path, "large.json");
        using var stream = File.Create(path);
        stream.SetLength(VaultFileReader.MaxInputBytes + 1);
        return path;
    }

    /// <summary>Writes an unencrypted Bitwarden export with one kept login and some items in the trash.</summary>
    /// <param name="deleted">How many items in the trash the export holds.</param>
    /// <returns>The path of the file.</returns>
    public string BitwardenExportWithTrash(int deleted)
    {
        string trash = string.Concat(Enumerable.Range(0, deleted).Select(index =>
            ",{\"id\":\"old-" + index + "\",\"type\":2,\"name\":\"Old\",\"notes\":\"fixture keep me\",\"deletedDate\":\"2026-01-01T00:00:00Z\"}"));
        string path = Path.Combine(_directory.Path, "trash.json");
        File.WriteAllText(path, "{\"encrypted\":false,\"folders\":[],\"items\":[{\"id\":\"kept\",\"type\":2,\"name\":\"Kept\",\"notes\":\"fixture\"}" + trash + "]}");
        return path;
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
