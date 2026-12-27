using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Packages;

namespace SharedKernel.Workstation.Tool;

/// <summary>Creates the steps that install the release assets and the packages of a repository.</summary>
internal static class PackageSteps
{
    /// <summary>Reads each package file that the repository has, and returns its steps in their order.</summary>
    /// <param name="root">The absolute root of the repository.</param>
    /// <param name="host">The host.</param>
    /// <param name="client">Downloads the release assets.</param>
    /// <param name="allowElevation">Whether packages may use <c>sudo</c>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">A file is not valid, or another account can change it.</exception>
    public static async Task<IReadOnlyList<IConvergenceStep>> Read(
        string root, ToolHost host, HttpClient client, bool allowElevation, CancellationToken cancellationToken)
    {
        var directory = FilePaths.ResolveLinks(root);
        var externals = Declares(directory, ExternalsConfiguration.RelativePath)
            ? new ExternalAssetsStep(
                new ExternalAssetInstaller(client, host.Executables, host.Workstation.RequireHome(), directory),
                await ExternalsConfiguration.ReadTrusted(directory, cancellationToken).ConfigureAwait(false))
            : null;
        var packages = Declares(directory, PackagesConfiguration.RelativePath)
            ? new PackagesStep(
                new PackageSetup(await PackagesConfiguration.Read(directory, cancellationToken).ConfigureAwait(false), SetupHost(directory, host)),
                allowElevation)
            : null;
        return (externals, packages) switch
        {
            (null, null) => [],
            (null, { } only) => [only],
            ({ } only, null) => [only],
            ({ } first, { } second) => [first, second, first.AfterPackages()],
        };
    }

    // WHY: A link counts as declared, also one that leads nowhere, so that the trusted read refuses it instead of nobody naming it.
    private static bool Declares(string root, string path) => new FileInfo(Path.Join(root, path)) is { Exists: true } or { LinkTarget: not null };

    private static PackageSetupHost SetupHost(string root, ToolHost host) => new(
        host.Executables,
        host.PackageObserver,
        host.Workstation.Changer,
        PackageHttp.CreateDownloadClient,
        host.Workstation.RequireHome(),
        root)
    {
        IsElevated = host.Workstation.IsElevated,
    };
}
