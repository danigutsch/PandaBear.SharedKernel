using System.IO.Compression;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Builds and reads tar and ZIP fixtures with the same member payloads.</summary>
internal static class SingleFileArchiveFixture
{
    /// <summary>Reads the expected tool using the selected format.</summary>
    internal static async Task<byte[]> Read(bool zip, Stream archive, int maxBytes)
        => await (zip ? ZipContent.ReadSingleFile(archive, "tool", maxBytes, TestContext.Current.CancellationToken)
               : TarContent.ReadSingleFile(archive, "tool", maxBytes, TestContext.Current.CancellationToken));

    /// <summary>Creates an archive containing one file for each supplied name.</summary>
    internal static MemoryStream Create(bool zip, params string[] names)
    {
        if (!zip)
        {
            return TarFixture.Create([.. names.Select(name => new TarEntrySpec(name, "binary"))]);
        }

        var archive = new MemoryStream();
        using (var writer = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in names)
            {
                using var entry = writer.CreateEntry(name).Open();
                entry.Write("binary"u8);
            }
        }

        archive.Position = 0;
        return archive;
    }
}
