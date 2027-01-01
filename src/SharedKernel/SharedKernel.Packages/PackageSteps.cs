using SharedKernel.Convergence;

namespace SharedKernel.Packages;

/// <summary>Creates the steps that install the release assets and the packages of a repository.</summary>
public static class PackageSteps
{
    /// <summary>Reads each package file that the repository has, and returns its steps in their order.</summary>
    /// <param name="root">The absolute root of the repository, with its links resolved by the caller.</param>
    /// <param name="host">The host.</param>
    /// <param name="client">Downloads the release assets.</param>
    /// <param name="allowElevation">Whether packages may use <c>sudo</c>.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">A file is not valid, or another account can change it.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task<IReadOnlyList<IConvergenceStep>> Read(
        string root, PackageHost host, HttpClient client, bool allowElevation, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(client);
        var externals = Declares(root, ExternalsConfiguration.RelativePath)
            ? new ExternalAssetsStep(
                host.Externals(client, Home(host), root),
                await ExternalsConfiguration.ReadTrusted(root, ct).ConfigureAwait(false))
            : null;
        var packages = Declares(root, PackagesConfiguration.RelativePath)
            ? new PackagesStep(
                host.Setup(await PackagesConfiguration.ReadTrusted(root, ct).ConfigureAwait(false), root),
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

    private static string Home(PackageHost host) =>
        host.HomeDirectory ?? throw new InvalidOperationException("The account has no home directory.");
}
