using System.Formats.Tar;

namespace SharedKernel.Repository.Tests;

/// <summary>
/// Builds the bytes of a tar archive entry by entry, so a test can serve a release archive with any content, including
/// entries that staging must not write.
/// </summary>
internal sealed class CandidateTar
{
    private readonly List<PaxTarEntry> _entries = [];

    /// <summary>Returns the archive of every package of <paramref name="scope"/>, in name order.</summary>
    public static byte[] Of(CandidateStagingScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var tar = new CandidateTar();
        foreach (var name in scope.PackageNames)
        {
            tar.File(name, scope.Packages[name]);
        }

        return tar.Build();
    }

    /// <summary>Adds a regular file named <paramref name="name"/> with <paramref name="content"/>.</summary>
    public CandidateTar File(string name, byte[] content)
    {
        _entries.Add(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(content) });
        return this;
    }

    /// <summary>Adds an entry without content, such as a directory, or a link to <paramref name="linkName"/>.</summary>
    public CandidateTar Entry(TarEntryType type, string name, string? linkName = null)
    {
        var entry = new PaxTarEntry(type, name);
        if (linkName is not null)
        {
            entry.LinkName = linkName;
        }

        _entries.Add(entry);
        return this;
    }

    /// <summary>Returns the archive bytes.</summary>
    public byte[] Build()
    {
        using var stream = new MemoryStream();
        using (var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var entry in _entries)
            {
                writer.WriteEntry(entry);
            }
        }

        return stream.ToArray();
    }
}
