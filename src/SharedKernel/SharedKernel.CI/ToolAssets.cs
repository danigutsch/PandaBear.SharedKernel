using System.Globalization;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// Packs the files of a built tool into one reproducible tar archive and a manifest of SHA-256 hashes, which a release
/// publishes beside a candidate's packages, and verifies a download against them. A consumer pins one hash and runs the
/// published tool instead of building it.
/// </summary>
public static class ToolAssets
{
    /// <summary>The file name of the manifest, and of its release asset.</summary>
    public const string ManifestFileName = "tool-assets.json";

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
        ToolAssetManifest.RequireValid(version, revision, platform);
        var files = ToolAssetArchive.List(input);
        var directory = Path.GetFullPath(output);
        Directory.CreateDirectory(directory);
        var archive = Path.Combine(directory, ArchiveName(platform));

        // WHY: Each file is written beside its target and moved into place, so a failed run leaves no partial archive or manifest.
        var temporary = archive + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var hashes = await ToolAssetArchive.Write(files, temporary, ct).ConfigureAwait(false);
            var archiveHash = await ToolAssetArchive.Hash(temporary, ct).ConfigureAwait(false);
            File.Move(temporary, archive, overwrite: true);
            var manifest = ToolAssetManifest.Create(revision, version, platform, ArchiveName(platform), archiveHash, hashes);
            AtomicFile.Replace(Path.Combine(directory, ManifestFileName), Encoding.UTF8.GetBytes(manifest));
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
        var root = ToolAssetManifest.Parse(json, source);
        var name = Path.GetFileName(archive);
        var expected = root["archive"]?[name]?.GetValue<string>()
            ?? throw new InvalidDataException($"{source} does not list {name}.");
        var actual = await ToolAssetArchive.Hash(archive, ct).ConfigureAwait(false);
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{name} does not match its SHA-256 hash in {ManifestFileName}.");
        }

        if (pinnedSha256 is not null && !string.Equals(actual, pinnedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{name} does not match the pinned SHA-256.");
        }

        await ToolAssetVerifier.VerifyFiles(archive, root["files"]!.AsObject(), source, ct).ConfigureAwait(false);
        await writer.WriteLineAsync($"Verified {name}.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
    }
}
