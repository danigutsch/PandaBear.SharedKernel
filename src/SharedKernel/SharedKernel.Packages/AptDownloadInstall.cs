using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Installs a declared apt package from its pinned file. Only its dependencies come from the configured apt sources.</summary>
/// <param name="downloads">The declared files.</param>
/// <param name="createClient">Creates the client of one download.</param>
internal sealed class AptDownloadInstall(IReadOnlyList<AptDownload> downloads, Func<HttpClient> createClient)
{
    private const string FileName = "package.deb";

    /// <summary>Reports whether a file is declared for <paramref name="requirement"/>.</summary>
    public bool Provides(PackageRequirement requirement) => For(requirement).Any();

    /// <summary>
    /// Downloads the file for the architecture of the host and hands it to apt. The content is checked against its SHA-256
    /// before it is written, and again, with the package fields, on the copy in a directory that only root can change; apt
    /// installs that copy.
    /// </summary>
    public async Task<Result> Install(PackageRequirement requirement, IProcessRunner runner, CancellationToken cancellationToken)
    {
        var native = await AptBootstrap.Command(runner, "dpkg", ["--print-architecture"], cancellationToken).ConfigureAwait(false);
        if (native.IsFailure)
        {
            return native.ToResult();
        }

        var architecture = native.Value.TrimEnd();
        if (For(requirement).OrderBy(static download => download.Architecture == "all").FirstOrDefault(download => download.Architecture == architecture || download.Architecture == "all") is not { } selected)
        {
            return Result.Error($"No download of {requirement} is declared for the architecture {architecture}.");
        }

        var staging = Directory.CreateTempSubdirectory("sharedkernel-packages-");
        try
        {
            using (var client = createClient())
            {
                var content = await PinnedAsset.Download(client, new Uri(selected.Url), selected.Sha256, PinnedAsset.MaxBytes, cancellationToken).ConfigureAwait(false);
                await File.WriteAllBytesAsync(Path.Combine(staging.FullName, FileName), content, cancellationToken).ConfigureAwait(false);
            }

            var pin = PackagePin.Create(requirement.Version, "sha256:" + selected.Sha256).Value;
            var bundle = new AptBundle(staging.FullName, [new AptArchive(FileName, requirement.Name, selected.Architecture, pin)]);
            return await new AptBootstrap(runner, new SudoProcessRunner(runner))
                .ApplyFile(PackageSet.Create([requirement]).Value, bundle, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or TimeoutException or IOException or UnauthorizedAccessException)
        {
            return Result.Error($"The file of {requirement} was not installed: {exception.Message}");
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    private IEnumerable<AptDownload> For(PackageRequirement requirement) =>
        downloads.Where(download => download.Name == requirement.Name.Value && download.Version == requirement.Version?.Value);
}
