using System.Formats.Tar;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// Packs the files of a built tool into one reproducible tar archive and a manifest of SHA-256 hashes, which a release
/// publishes beside a candidate's packages, and verifies a download against them. A consumer pins one hash and runs the
/// published tool instead of building it.
/// </summary>
public static partial class ToolAssets
{
    /// <summary>The file name of the manifest, and of its release asset.</summary>
    public const string ManifestFileName = "tool-assets.json";

    private const int BufferSize = 81_920;
    private const UnixFileMode DataMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode ExecutableMode = DataMode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    // Every entry carries this time instead of the file's, so the same files always give the same archive bytes.
    private static readonly DateTimeOffset EntryTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Gets the file name of the archive that <see cref="Pack"/> writes for <paramref name="platform"/>.</summary>
    /// <param name="platform">The runtime identifier, such as <c>linux-x64</c>.</param>
    public static string ArchiveName(string platform) => $"tool-assets-{platform}.tar";

    /// <summary>
    /// Writes <c>tool-assets-&lt;platform&gt;.tar</c> and <c>tool-assets.json</c> to <paramref name="output"/>. The archive holds
    /// every file of <paramref name="input"/> in ordinal name order with a fixed owner and time; a file that is executable
    /// for its owner stays executable. The manifest records the library revision, the package version, the platform, the
    /// SHA-256 hash of the archive, and the hash of each file.
    /// </summary>
    /// <param name="input">The directory of published tool files. It holds files only.</param>
    /// <param name="output">The directory that receives the archive and the manifest. It is created if it is missing.</param>
    /// <param name="version">The package version of the candidate the tool belongs to.</param>
    /// <param name="revision">The library commit the tool was built from, as 40 lowercase hexadecimal characters.</param>
    /// <param name="platform">The runtime identifier, such as <c>linux-x64</c>.</param>
    /// <param name="writer">Receives the result line.</param>
    /// <param name="ct">Cancels reading and writing.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The input does not exist, holds no files or a directory, or an argument is not valid.</exception>
    public static async Task Pack(
        string input, string output, string version, string revision, string platform, TextWriter writer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(writer);
        RequireValid(version, revision, platform);
        var files = ListFiles(input);
        var directory = Path.GetFullPath(output);
        Directory.CreateDirectory(directory);
        var archive = Path.Combine(directory, ArchiveName(platform));

        // WHY: Each file is written beside its target and moved into place, so a failed run leaves no partial archive or manifest.
        var temporary = archive + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var hashes = await WriteArchive(files, temporary, ct).ConfigureAwait(false);
            var archiveHash = await HashFile(temporary, ct).ConfigureAwait(false);
            File.Move(temporary, archive, overwrite: true);
            var manifest = new JsonObject
            {
                ["libraryRevision"] = revision,
                ["packageVersion"] = version,
                ["platform"] = platform,
                ["archive"] = new JsonObject { [ArchiveName(platform)] = archiveHash },
                ["files"] = new JsonObject(hashes.Select(static hash => KeyValuePair.Create(hash.Key, (JsonNode?)hash.Value))),
            };
            AtomicFile.Replace(Path.Combine(directory, ManifestFileName), Encoding.UTF8.GetBytes(manifest.ToJsonString(WriteOptions) + Environment.NewLine));
        }
        finally
        {
            File.Delete(temporary);
        }

        await writer.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"Wrote {archive}: {files.Length} {(files.Length == 1 ? "file" : "files")}.").AsMemory(),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies that <paramref name="archive"/> is the archive that <paramref name="manifest"/> lists, byte for byte, and
    /// that each of its files matches the hash that the manifest records. With <paramref name="pinnedSha256"/> the
    /// archive must also have that hash, so a consumer that pins one value does not trust the manifest it downloaded.
    /// </summary>
    /// <param name="manifest">Path of <c>tool-assets.json</c>.</param>
    /// <param name="archive">Path of the archive.</param>
    /// <param name="pinnedSha256">The hash the consumer pinned, or <see langword="null"/> to check against the manifest only.</param>
    /// <param name="writer">Receives the result line.</param>
    /// <param name="ct">Cancels reading.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="pinnedSha256"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The manifest is not valid, or the archive or one of its files does not match.</exception>
    public static async Task Verify(string manifest, string archive, string? pinnedSha256, TextWriter writer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(writer);
        var source = "The manifest " + manifest;
        var json = await BoundedFile.Read(manifest, 1024 * 1024, source, ct).ConfigureAwait(false);
        var root = ParseManifest(json, source);
        var name = Path.GetFileName(archive);
        var expected = root["archive"]?[name]?.GetValue<string>()
            ?? throw new InvalidDataException($"{source} does not list {name}.");
        var actual = await HashFile(archive, ct).ConfigureAwait(false);
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{name} does not match its SHA-256 hash in {ManifestFileName}.");
        }

        if (pinnedSha256 is not null && !string.Equals(actual, pinnedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{name} does not match the pinned SHA-256.");
        }

        await VerifyFiles(archive, root["files"]!.AsObject(), source, ct).ConfigureAwait(false);
        await writer.WriteLineAsync($"Verified {name}.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
    }

    private static void RequireValid(string version, string revision, string platform)
    {
        if (!Version().IsMatch(version))
        {
            throw new InvalidOperationException("The version may contain only letters, digits, '.', and '-'.");
        }

        if (!Revision().IsMatch(revision))
        {
            throw new InvalidOperationException("The revision must be 40 lowercase hexadecimal characters.");
        }

        if (!Platform().IsMatch(platform))
        {
            throw new InvalidOperationException("The platform may contain only lowercase letters, digits, and '-'.");
        }
    }

    private static string[] ListFiles(string input)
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

    private static async Task<SortedDictionary<string, string>> WriteArchive(string[] files, string path, CancellationToken ct)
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

    private static JsonObject ParseManifest(ReadOnlySpan<byte> json, string source)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json)?.AsObject();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException($"{source} is not a valid tool assets manifest.", exception);
        }

        return root?["archive"] is JsonObject && root["files"] is JsonObject
            ? root
            : throw new InvalidDataException($"{source} is not a valid tool assets manifest: it needs archive and files.");
    }

    private static async Task VerifyFiles(string archive, JsonObject files, string source, CancellationToken ct)
    {
        var stream = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            var reader = new TarReader(stream);
            await using (reader.ConfigureAwait(false))
            {
                HashSet<string> seen = new(StringComparer.Ordinal);
                while (await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false) is { DataStream: { } data } entry)
                {
                    var expected = files[entry.Name]?.GetValue<string>()
                        ?? throw new InvalidDataException($"{entry.Name} in the archive is not listed by {source}.");
                    var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(data, ct).ConfigureAwait(false));
                    if (!string.Equals(actual, expected, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException($"{entry.Name} in the archive does not match its SHA-256 hash in {ManifestFileName}.");
                    }

                    seen.Add(entry.Name);
                }

                if (files.Select(static file => file.Key).FirstOrDefault(name => !seen.Contains(name)) is { } missing)
                {
                    throw new InvalidDataException($"{missing} is listed by {source} but missing from the archive.");
                }
            }
        }
    }

    private static async Task<string> HashFile(string path, CancellationToken ct)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false));
        }
    }

    [GeneratedRegex("^[A-Za-z0-9.-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Version();

    [GeneratedRegex("^[0-9a-f]{40}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Revision();

    [GeneratedRegex("^[a-z0-9-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Platform();
}
