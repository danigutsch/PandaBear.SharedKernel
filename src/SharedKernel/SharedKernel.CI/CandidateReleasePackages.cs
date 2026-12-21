using System.Net;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>
/// Downloads the packages of one release into a staging directory: all at once from the release's
/// <see cref="CandidateArchive.FileName"/> when it has one, and one by one otherwise. Every byte it downloads counts
/// toward the total download limit.
/// </summary>
internal sealed class CandidateReleasePackages(ReleaseAssetClient assets, IReleaseAssets release, string tag, CandidateDownloadLimits limits)
{
    private const int BufferSize = 81_920;

    private long _downloaded;

    private string TotalLimit => "the total download limit of " + DataSize.Format(limits.MaxTotalBytes);

    /// <summary>
    /// Downloads the release's archive and extracts into <paramref name="directory"/> the packages of
    /// <paramref name="missing"/> that it holds. The caller verifies their hashes.
    /// </summary>
    /// <param name="missing">The package file names that the output lacks.</param>
    /// <param name="directory">The staging directory.</param>
    /// <param name="error">Receives a note when the archive exists but could not be downloaded.</param>
    /// <param name="ct">Cancels the download.</param>
    /// <returns>
    /// The names of the extracted packages. It is empty when the release has no archive, which is not reported, and when
    /// the download failed, which is: the caller then downloads each package.
    /// </returns>
    /// <exception cref="InvalidDataException">The archive is larger than the total download limit, is not a tar archive, or holds a package over the per-package limit.</exception>
    public async Task<HashSet<string>> StageArchive(IReadOnlyCollection<string> missing, string directory, TextWriter error, CancellationToken ct)
    {
        var path = Path.Combine(directory, CandidateArchive.FileName);
        try
        {
            try
            {
                var uri = await release.Locate(tag, CandidateArchive.FileName, ct).ConfigureAwait(false);
                await Fetch(uri, path, limits.MaxTotalBytes, TotalLimit, ct).ConfigureAwait(false);
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                // WHY: Releases published before the archive existed have none.
                return [];
            }
            catch (Exception exception) when (exception is HttpRequestException or TimeoutException or IOException && !ct.IsCancellationRequested)
            {
                await error.WriteLineAsync(
                    ($"{CandidateArchive.FileName} was not used, so each missing package is downloaded on its own: "
                        + ControlCharacters.Escape(exception.Message)).AsMemory(),
                    CancellationToken.None).ConfigureAwait(false);
                return [];
            }

            return await CandidateArchiveReader.Extract(path, missing, directory, limits.MaxPackageBytes, ct).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Downloads the package named <paramref name="name"/> to <paramref name="destination"/>, a new file.</summary>
    /// <exception cref="HttpRequestException">The server refused the request, or a redirect left HTTPS.</exception>
    /// <exception cref="InvalidDataException">The package is larger than the per-package limit or than what is left of the total limit.</exception>
    /// <exception cref="TimeoutException">An attempt took longer than the request timeout.</exception>
    public async Task Download(string name, string destination, CancellationToken ct)
    {
        var uri = await release.Locate(tag, name, ct).ConfigureAwait(false);
        await Fetch(uri, destination, limits.MaxPackageBytes, "the per-package limit of " + DataSize.Format(limits.MaxPackageBytes), ct).ConfigureAwait(false);
    }

    // A failed download counts what it wrote, so an archive that breaks off still uses up the total limit.
    private async Task Fetch(Uri uri, string destination, long maxFileBytes, string fileLimit, CancellationToken ct)
    {
        var remaining = limits.MaxTotalBytes - _downloaded;
        var (maxBytes, limit) = remaining < maxFileBytes
            ? (remaining, TotalLimit)
            : (maxFileBytes, fileLimit);
        var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            try
            {
                await assets.Copy(uri, file, maxBytes, limit, ct).ConfigureAwait(false);
            }
            finally
            {
                _downloaded += file.Length;
            }
        }
    }
}
