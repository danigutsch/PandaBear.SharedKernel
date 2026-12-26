using System.Globalization;
using System.Net.Http.Headers;

namespace SharedKernel.CI;

/// <summary>
/// Moves the inputs of a job image, the files that the recipe's <c>SHA256SUMS</c> lists, between a directory and one
/// uncompressed tar archive, so that a rebuild takes them from a pinned address instead of one machine's directory.
/// </summary>
/// <param name="createHttpHandler">Creates the HTTP handler of one <see cref="Fetch"/>, which disposes it.</param>
/// <param name="userAgent">Names the caller in the request.</param>
public sealed class ImageInputsArchive(Func<HttpMessageHandler> createHttpHandler, ProductInfoHeaderValue userAgent)
{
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
            (bytes, hash) = await ImageInputsPacker.Write(listed, inputs, temporary, ct).ConfigureAwait(false);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        await output.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"Wrote {target}: {ImageInputList.Count(listed.Count)}, {bytes} bytes, SHA-256 {hash}.").AsMemory(),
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
        using (var client = new HttpClient(createHttpHandler(), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan })
        {
            client.DefaultRequestHeaders.UserAgent.Add(userAgent);
            await ImageInputsUnpacker.Download(new ReleaseAssetClient(client, timeProvider, Limits), request, archive, ct).ConfigureAwait(false);
        }

        var files = Directory.CreateDirectory(Path.Combine(scratch.FullPath, Files)).FullName;
        await ImageInputsUnpacker.Unpack(archive, listed, files, ct).ConfigureAwait(false);

        // WHY: The files appear under their final name only once every one is verified.
        Directory.Move(files, target);
        await output.WriteLineAsync($"Fetched {ImageInputList.Count(listed.Count)} into {target}.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
    }
}
