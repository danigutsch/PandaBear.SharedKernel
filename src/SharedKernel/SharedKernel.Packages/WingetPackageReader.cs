using System.Text.Json;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// Reads the installed packages that WinGet knows from its community source, with <c>winget export</c> to a private temporary
/// file. It changes nothing on the host.
/// </summary>
/// <remarks>
/// The export names no installed version that an exact requirement can be checked against, so every package has the version
/// <c>unknown</c>. A package that WinGet lists twice, for example in two versions side by side, is listed once.
/// </remarks>
/// <param name="runner">Runs <c>winget</c>.</param>
/// <param name="winget">The absolute path of <c>winget</c>.</param>
/// <param name="acceptAgreements">Whether the agreement of the source is accepted, which WinGet asks for once for each account.</param>
internal sealed class WingetPackageReader(IProcessRunner runner, string winget, bool acceptAgreements) : IPackageReader
{
    /// <summary>The name of the community source.</summary>
    public const string Source = "winget";

    private const string SourceIdentifier = "Microsoft.Winget.Source_8wekyb3d8bbwe";
    private const string SourceAddress = "https://cdn.winget.microsoft.com/cache";
    private const string Unreadable = "winget wrote a package list that cannot be read.";
    private const int MaxExportBytes = 4 * 1024 * 1024;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<InstalledPackage>>> ListInstalled(CancellationToken cancellationToken)
    {
        var directory = Directory.CreateTempSubdirectory("sharedkernel-packages-");
        try
        {
            var export = Path.Combine(directory.FullName, "installed.json");
            string[] arguments = ["export", "--output", export, "--source", Source, "--disable-interactivity"];
            var (_, failure) = await PackageReaderSupport.Run(
                runner, winget, "winget", acceptAgreements ? [.. arguments, "--accept-source-agreements"] : arguments, cancellationToken).ConfigureAwait(false);
            if (failure is not null)
            {
                return PackageReaderSupport.Failure(failure);
            }

            return await BoundedReader.ReadFile(export, MaxExportBytes, cancellationToken).ConfigureAwait(false) is { } content
                ? Parse(content)
                : PackageReaderSupport.Failure("winget wrote a package list that is too large.");
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return PackageReaderSupport.Failure(Unreadable);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Result<IReadOnlyList<InstalledPackage>> Parse(byte[] content)
    {
        using var export = JsonDocument.Parse(content, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var sources = export.RootElement.GetProperty("Sources");
        if (sources.GetArrayLength() == 0)
        {
            return PackageReaderSupport.Finish("winget", []);
        }

        if (sources.GetArrayLength() > 1)
        {
            return PackageReaderSupport.Failure("winget exported more than one source.");
        }

        var details = sources[0].GetProperty("SourceDetails");
        if (details.GetProperty("Name").GetString() != Source
            || details.GetProperty("Identifier").GetString() != SourceIdentifier
            || details.GetProperty("Argument").GetString() != SourceAddress)
        {
            return PackageReaderSupport.Failure($"winget exported packages from another source than {SourceAddress}.");
        }

        Dictionary<string, InstalledPackage> packages = new(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in sources[0].GetProperty("Packages").EnumerateArray())
        {
            var identifier = entry.GetProperty("PackageIdentifier").GetString() ?? string.Empty;
            if (PackageReaderSupport.TryCreate(identifier, "unknown") is not { } package)
            {
                return PackageReaderSupport.Failure(Unreadable);
            }

            packages.TryAdd(identifier, package);
        }

        return PackageReaderSupport.Finish("winget", [.. packages.Values]);
    }
}
