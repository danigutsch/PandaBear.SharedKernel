using System.Formats.Tar;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>
/// Moves the inputs of a job image, the files that the recipe's <c>SHA256SUMS</c> lists, between a directory and one
/// uncompressed tar archive, so that a rebuild takes them from a pinned address instead of one machine's directory.
/// </summary>
/// <param name="createHttpHandler">Creates the HTTP handler of one <see cref="Fetch"/>, which disposes it.</param>
/// <param name="userAgent">Names the caller in the request.</param>
public sealed class ImageInputsArchive(Func<HttpMessageHandler> createHttpHandler, ProductInfoHeaderValue userAgent)
{
    private const int BufferSize = 81_920;
    private const string Scratch = "archive.tar";
    private const string Files = "files";

    /// <summary>Gets the timeout, the attempts and the retry delay of the download.</summary>
    public CandidateDownloadLimits Limits { get; init; } = CandidateDownloadLimits.Default;

    /// <summary>Gets the clock of the download's timeout and retries, or <see langword="null"/> for the system clock.</summary>
    public TimeProvider? DownloadTimeProvider { get; init; }

    /// <summary>
    /// Writes an archive of exactly the files that <paramref name="checksums"/> lists, after verifying the SHA-256 of each
    /// in <paramref name="inputs"/>. The entries are in ordinal path order and carry a fixed mode, owner and time, so the
    /// same inputs always give the same bytes. A file that the list does not name is left out.
    /// </summary>
    /// <param name="checksums">The <c>SHA256SUMS</c> file.</param>
    /// <param name="inputs">The directory that holds the listed files.</param>
    /// <param name="archive">The archive file to write. It is replaced only once it is complete.</param>
    /// <param name="output">Receives the result line, which ends with the SHA-256 of the archive.</param>
    /// <param name="ct">Cancels reading and writing.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The list is missing or malformed, or a listed file is missing or does not match its hash.</exception>
    public static async Task Pack(string checksums, string inputs, string archive, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(checksums);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(output);
        var listed = await ImageInputList.Read(checksums, ct).ConfigureAwait(false);
        var target = Path.GetFullPath(archive);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        // WHY: The archive is written beside its target and moved into place, so a failed run leaves no partial archive.
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        long bytes;
        string hash;
        try
        {
            (bytes, hash) = await Write(listed, inputs, temporary, ct).ConfigureAwait(false);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        await output.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"Wrote {target}: {Count(listed.Count)}, {bytes} bytes, SHA-256 {hash}.").AsMemory(),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Downloads the archive of <paramref name="request"/> over HTTPS without credentials, requires its SHA-256, and
    /// writes its files into a new output directory. Every entry must be a regular file that the checksum list names
    /// once and must match its hash there, and every listed file must be in the archive; otherwise nothing is written.
    /// </summary>
    /// <param name="request">The archive, its hash, the checksum list and the output directory.</param>
    /// <param name="output">Receives the result line.</param>
    /// <param name="ct">Cancels the download and the writing.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The address is not absolute HTTPS, or the hash is not a lowercase SHA-256.</exception>
    /// <exception cref="InvalidOperationException">The output directory exists, or the checksum list is missing or malformed.</exception>
    /// <exception cref="InvalidDataException">The archive is too large, has another hash, is not a tar archive, or its files are not exactly the listed ones.</exception>
    /// <exception cref="HttpRequestException">The server refused the request, or a redirect left HTTPS.</exception>
    /// <exception cref="TimeoutException">An attempt took longer than the request timeout.</exception>
    public async Task Fetch(ImageInputsRequest request, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        if (request.Address is not { IsAbsoluteUri: true } address || address.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The address of the archive must be an absolute HTTPS address.", nameof(request));
        }

        if (!ImageInputList.Sha256Hex().IsMatch(request.Sha256))
        {
            throw new ArgumentException("The SHA-256 of the archive must be 64 lowercase hexadecimal digits.", nameof(request));
        }

        var target = Path.GetFullPath(request.Output);
        if (Directory.Exists(target) || File.Exists(target))
        {
            throw new InvalidOperationException($"The output directory already exists: {target}.");
        }

        var listed = await ImageInputList.Read(request.Checksums, ct).ConfigureAwait(false);
        var timeProvider = DownloadTimeProvider ?? TimeProvider.System;
        StagingScratch.SweepStale(target, timeProvider);
        using var scratch = StagingScratch.Create(target);
        var archive = Path.Combine(scratch.FullPath, Scratch);
        await Download(request, archive, timeProvider, ct).ConfigureAwait(false);
        var files = Directory.CreateDirectory(Path.Combine(scratch.FullPath, Files)).FullName;
        await Unpack(archive, listed, files, ct).ConfigureAwait(false);

        // WHY: The files appear under their final name only once every one is verified.
        Directory.Move(files, target);
        await output.WriteLineAsync($"Fetched {Count(listed.Count)} into {target}.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
    }

    private static string Count(int files) => files == 1 ? "1 file" : files.ToString(CultureInfo.InvariantCulture) + " files";

    private static async Task<(long Bytes, string Hash)> Write(SortedDictionary<string, string> listed, string inputs, string path, CancellationToken ct)
    {
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            var writer = new TarWriter(file, TarEntryFormat.Gnu, leaveOpen: true);
            await using (writer.ConfigureAwait(false))
            {
                foreach (var (name, hash) in listed)
                {
                    await WriteInput(writer, inputs, name, hash, ct).ConfigureAwait(false);
                }
            }

            await file.FlushAsync(ct).ConfigureAwait(false);
            file.Position = 0;
            return (file.Length, Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)));
        }
    }

    // The list has validated the name as a relative path without parent segments, so it stays in the directory.
    private static async Task WriteInput(TarWriter writer, string inputs, string name, string hash, CancellationToken ct)
    {
        var path = Path.Join(inputs, name);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"{ControlCharacters.Escape(name)} is not in the inputs directory.");
        }

        // WHY: The file is hashed and written through one handle that refuses writers, so the archive holds the verified bytes.
        var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (input.ConfigureAwait(false))
        {
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(input, ct).ConfigureAwait(false)), hash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{ControlCharacters.Escape(name)} does not match its SHA-256 in {ImageInputList.FileName}.");
            }

            input.Position = 0;
            await ReproducibleTar.WriteFile(writer, name, input, ct).ConfigureAwait(false);
        }
    }

    private async Task Download(ImageInputsRequest request, string archive, TimeProvider timeProvider, CancellationToken ct)
    {
        using var client = new HttpClient(createHttpHandler(), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(userAgent);
        var assets = new ReleaseAssetClient(client, timeProvider, Limits);
        var file = new FileStream(archive, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            await assets.Copy(request.Address, file, request.MaxBytes, "the archive limit of " + DataSize.Format(request.MaxBytes), ct).ConfigureAwait(false);
            await file.FlushAsync(ct).ConfigureAwait(false);
            file.Position = 0;
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)), request.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The archive at {request.Address} does not match the given SHA-256.");
            }
        }
    }

    private static async Task Unpack(string archive, SortedDictionary<string, string> listed, string files, CancellationToken ct)
    {
        var remaining = listed.Keys.ToHashSet(StringComparer.Ordinal);
        var stream = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            var reader = new TarReader(stream, leaveOpen: true);
            await using (reader.ConfigureAwait(false))
            {
                while (await Next(reader, ct).ConfigureAwait(false) is { } entry)
                {
                    // WHY: Only an exact listed name passes, and the list holds no path that leaves the directory.
                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || !remaining.Remove(entry.Name))
                    {
                        throw new InvalidDataException(
                            $"The archive holds {ControlCharacters.Escape(entry.Name)}, which is not a regular file that {ImageInputList.FileName} lists once.");
                    }

                    await WriteVerified(entry, Path.Join(files, entry.Name), listed[entry.Name], ct).ConfigureAwait(false);
                }
            }
        }

        if (remaining.Order(StringComparer.Ordinal).FirstOrDefault() is { } missing)
        {
            throw new InvalidDataException($"The archive lacks {ControlCharacters.Escape(missing)}, which {ImageInputList.FileName} lists.");
        }
    }

    private static async ValueTask<TarEntry?> Next(TarReader reader, CancellationToken ct)
    {
        try
        {
            return await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FormatException or EndOfStreamException or NotSupportedException or InvalidDataException)
        {
            throw new InvalidDataException("The archive is not a valid tar archive.", exception);
        }
    }

    private static async Task WriteVerified(TarEntry entry, string path, string hash, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            if (entry.DataStream is { } data)
            {
                await data.CopyToAsync(file, ct).ConfigureAwait(false);
            }

            // WHY: The written file is hashed, so the bytes that were checked are the bytes that a build reads.
            await file.FlushAsync(ct).ConfigureAwait(false);
            file.Position = 0;
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)), hash, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{ControlCharacters.Escape(entry.Name)} in the archive does not match its SHA-256 in {ImageInputList.FileName}.");
            }
        }
    }
}
