using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Creates synthetic recovery material and invokes the storage operator on local files.</summary>
internal sealed class BundleReadbackFixture : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>The private fixture archive.</summary>
    internal string Archive => Path.Join(_directory.Path, "bundle.gz");

    /// <summary>The independent expected content.</summary>
    internal string Manifest => Path.Join(_directory.Path, "manifest.json");

    /// <summary>Writes an archive with the specified ordered entries.</summary>
    internal void Write(params (string Name, string Value)[] files)
    {
        using var output = File.Create(Archive);
        using var gzip = new GZipStream(output, CompressionLevel.Fastest);
        using var writer = new TarWriter(gzip, TarEntryFormat.Pax);
        writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "./"));
        foreach (var (name, value) in files)
        {
            using var data = new MemoryStream(Encoding.UTF8.GetBytes(value));
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = data });
        }
    }

    /// <summary>Runs a comparison with an optional structured report.</summary>
    internal async Task<(int ExitCode, string Output, string Error)> Verify(string json, bool report = false)
    {
        await File.WriteAllTextAsync(Manifest, json, TestContext.Current.CancellationToken);
        string[] options = report ? ["--report-members"] : [];
        return await InventoryCommandHarness.Invoke(["storage", "verify-bundle", "--archive", Archive, "--manifest", Manifest, .. options]);
    }

    /// <inheritdoc/>
    public void Dispose() => _directory.Dispose();
}
