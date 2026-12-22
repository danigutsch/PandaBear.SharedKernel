using System.Formats.Tar;
using System.Security.Cryptography;

namespace SharedKernel.CI;

/// <summary>Lists the files of a tool, writes them as one reproducible tar archive, and hashes files.</summary>
internal static class ToolAssetArchive
{
    private const int BufferSize = 81_920;
    private const UnixFileMode DataMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode ExecutableMode = DataMode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    // Every entry carries this time instead of the file's, so the same files always give the same archive bytes.
    private static readonly DateTimeOffset EntryTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Lists the files of <paramref name="input"/> in ordinal name order.</summary>
    /// <param name="input">The directory of published tool files.</param>
    /// <exception cref="InvalidOperationException">The directory does not exist, holds a directory, or holds no files.</exception>
    public static string[] List(string input)
    {
        if (!Directory.Exists(input))
        {
            throw new InvalidOperationException($"The input directory does not exist: {input}.");
        }

        var directory = Directory.EnumerateDirectories(input).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal).FirstOrDefault();
        if (directory is not null)
        {
            throw new InvalidOperationException($"The input directory holds a directory, {directory}, but only files are packed: {input}.");
        }

        var names = Directory.EnumerateFiles(input).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal).ToArray();
        return names.Length == 0
            ? throw new InvalidOperationException($"The input directory has no files: {input}.")
            : [.. names.Select(name => Path.Combine(input, name))];
    }

    /// <summary>Writes <paramref name="files"/> to the archive at <paramref name="path"/>, which must not exist, and returns the SHA-256 hash of each file by name.</summary>
    /// <param name="files">The files, in the order they are written.</param>
    /// <param name="path">The archive path.</param>
    /// <param name="ct">Cancels reading and writing.</param>
    public static async Task<SortedDictionary<string, string>> Write(string[] files, string path, CancellationToken ct)
    {
        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            var writer = new TarWriter(file, TarEntryFormat.Gnu, leaveOpen: true);
            await using (writer.ConfigureAwait(false))
            {
                foreach (var source in files)
                {
                    var name = Path.GetFileName(source);
                    hashes[name] = await WriteEntry(writer, source, name, ct).ConfigureAwait(false);
                }
            }

            await file.FlushAsync(ct).ConfigureAwait(false);
        }

        return hashes;
    }

    /// <summary>Gets the lowercase hexadecimal SHA-256 hash of the file at <paramref name="path"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="ct">Cancels reading.</param>
    public static async Task<string> Hash(string path, CancellationToken ct)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false));
        }
    }

    private static async Task<string> WriteEntry(TarWriter writer, string source, string name, CancellationToken ct)
    {
        // WHY: The file is hashed and written through one handle that refuses writers, so the archive holds the hashed bytes.
        var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false));
            stream.Position = 0;
            var entry = new GnuTarEntry(TarEntryType.RegularFile, name)
            {
                Mode = IsExecutable(source) ? ExecutableMode : DataMode,
                Uid = 0,
                Gid = 0,
                UserName = string.Empty,
                GroupName = string.Empty,
                ModificationTime = EntryTime,
                AccessTime = EntryTime,
                ChangeTime = EntryTime,
                DataStream = stream,
            };
            await writer.WriteEntryAsync(entry, ct).ConfigureAwait(false);
            return hash;
        }
    }

    private static bool IsExecutable(string path) =>
        !OperatingSystem.IsWindows() && File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserExecute);
}
