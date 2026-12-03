using System.Formats.Tar;

namespace SharedKernel.Repository.Tests;

/// <summary>Reads back the entries of a tar archive, so a test can check what <c>pack-candidate-archive</c> wrote.</summary>
internal static class CandidateTarEntries
{
    /// <summary>Returns every entry of <paramref name="archive"/> in archive order.</summary>
    public static CandidateTarEntry[] Read(byte[] archive)
    {
        List<CandidateTarEntry> entries = [];
        using var stream = new MemoryStream(archive);
        using var reader = new TarReader(stream);
        while (reader.GetNextEntry(copyData: true) is { } entry)
        {
            using var content = new MemoryStream();
            entry.DataStream?.CopyTo(content);
            entries.Add(new CandidateTarEntry(entry.Name, entry.EntryType, entry.Mode, entry.Uid, entry.Gid, entry.ModificationTime, content.ToArray()));
        }

        return [.. entries];
    }
}
