using System.Formats.Tar;
using System.Globalization;
using System.Security.Cryptography;

namespace SharedKernel.CI;

/// <summary>
/// Packs the packages of a candidate into one uncompressed tar archive, which a release publishes beside the packages so
/// that staging downloads one file instead of one per package.
/// </summary>
public static class CandidateArchive
{
    /// <summary>The file name of the archive, and of its release asset.</summary>
    public const string FileName = "candidate-packages.tar";

    private const string ManifestName = "candidate.json";
    private const int BufferSize = 81_920;
    private const UnixFileMode EntryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    // Every entry carries this time instead of the file's, so the same packages always give the same archive bytes.
    private static readonly DateTimeOffset EntryTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Writes an archive of exactly the packages that <c>candidate.json</c> in <paramref name="candidateDirectory"/> lists in
    /// <c>packageSha256</c>, after verifying the SHA-256 hash of each. The entries are in ordinal name order and carry a
    /// fixed mode, owner, and time, so the same candidate always gives the same bytes. Packages are stored as they are:
    /// they are already compressed.
    /// </summary>
    /// <param name="candidateDirectory">The directory that holds <c>candidate.json</c> and its packages.</param>
    /// <param name="archive">The archive file to write. It is replaced only once it is complete.</param>
    /// <param name="output">Receives the result line.</param>
    /// <param name="ct">Cancels reading and writing.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The directory has no <c>candidate.json</c>, or a listed package is missing.</exception>
    /// <exception cref="InvalidDataException"><c>candidate.json</c> is not a valid manifest, or a package does not match its hash.</exception>
    public static async Task Pack(string candidateDirectory, string archive, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(candidateDirectory);
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(output);
        var manifest = Path.Combine(candidateDirectory, ManifestName);
        if (!File.Exists(manifest))
        {
            throw new InvalidOperationException($"The candidate directory has no {ManifestName}: {candidateDirectory}.");
        }

        var source = "The manifest " + manifest;
        var pin = CandidatePin.Parse(await BoundedFile.Read(manifest, CandidatePin.MaxBytes, source, ct).ConfigureAwait(false), source);
        var target = Path.GetFullPath(archive);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        // WHY: The archive is written beside its target and moved into place, so a failed run leaves no partial archive.
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        long bytes;
        try
        {
            bytes = await Write(pin, candidateDirectory, temporary, ct).ConfigureAwait(false);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        var count = pin.PackageSha256.Count;
        await output.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"Wrote {target}: {count} {(count == 1 ? "package" : "packages")}, {bytes} bytes.").AsMemory(),
            CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task<long> Write(CandidatePin pin, string directory, string path, CancellationToken ct)
    {
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            var writer = new TarWriter(file, TarEntryFormat.Gnu, leaveOpen: true);
            await using (writer.ConfigureAwait(false))
            {
                foreach (var (name, hash) in pin.PackageSha256.OrderBy(static package => package.Key, StringComparer.Ordinal))
                {
                    await WritePackage(writer, directory, name, hash, ct).ConfigureAwait(false);
                }
            }

            await file.FlushAsync(ct).ConfigureAwait(false);
            return file.Length;
        }
    }

    // The pin has validated the name, which holds only letters, digits, '.', and '-', so it stays in the directory.
    private static async Task WritePackage(TarWriter writer, string directory, string name, string hash, CancellationToken ct)
    {
        var path = Path.Combine(directory, name);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"The candidate directory has no {name}, which {ManifestName} lists.");
        }

        // WHY: The package is hashed and written through one handle that refuses writers, so the archive holds the verified bytes.
        var package = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (package.ConfigureAwait(false))
        {
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(package, ct).ConfigureAwait(false)), hash, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{name} does not match its SHA-256 hash in {ManifestName}.");
            }

            package.Position = 0;
            var entry = new GnuTarEntry(TarEntryType.RegularFile, name)
            {
                Mode = EntryMode,
                Uid = 0,
                Gid = 0,
                UserName = string.Empty,
                GroupName = string.Empty,
                ModificationTime = EntryTime,
                AccessTime = EntryTime,
                ChangeTime = EntryTime,
                DataStream = package,
            };
            await writer.WriteEntryAsync(entry, ct).ConfigureAwait(false);
        }
    }
}
