using System.Formats.Tar;

namespace SharedKernel.CI;

/// <summary>Writes tar entries whose bytes depend only on the name and the content of a file.</summary>
internal static class ReproducibleTar
{
    private const UnixFileMode EntryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    // Every entry carries this time instead of the file's, so the same files always give the same archive bytes.
    private static readonly DateTimeOffset EntryTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Writes <paramref name="content"/> from its current position as the regular file <paramref name="name"/>, with a fixed mode, owner and time.</summary>
    public static async Task WriteFile(TarWriter writer, string name, Stream content, CancellationToken ct) =>
        await writer.WriteEntryAsync(
            new GnuTarEntry(TarEntryType.RegularFile, name)
            {
                Mode = EntryMode,
                Uid = 0,
                Gid = 0,
                UserName = string.Empty,
                GroupName = string.Empty,
                ModificationTime = EntryTime,
                AccessTime = EntryTime,
                ChangeTime = EntryTime,
                DataStream = content,
            },
            ct).ConfigureAwait(false);
}
