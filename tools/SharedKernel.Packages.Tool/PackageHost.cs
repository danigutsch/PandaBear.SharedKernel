using SharedKernel.Processes;

namespace SharedKernel.Packages.Tool;

/// <summary>The programs of this host, and how a declaration wants them selected.</summary>
internal sealed class PackageHost(IExecutableResolver executables, IProcessRunner observer, IProcessRunner installer, string? homeDirectory)
{
    // A service account can have no home; the root directory holds no user configuration.
    private readonly string _startDirectory = homeDirectory ?? Path.GetPathRoot(Environment.CurrentDirectory)!;

    /// <summary>Gets the user's home directory, or <see langword="null"/> when it is unknown.</summary>
    public string? HomeDirectory => homeDirectory;

    /// <summary>Creates the installer of external assets below <paramref name="home"/> for the repository at <paramref name="root"/>.</summary>
    public ExternalAssetInstaller Externals(HttpClient client, string home, string root) => new(client, executables, home, root);

    /// <summary>Creates the read-only inventory for <paramref name="configuration"/>.</summary>
    public async Task<PackageInventory> Inventory(PackagesConfiguration configuration, CancellationToken cancellationToken) =>
        await SelectMise(configuration, cancellationToken).ConfigureAwait(false) is { } mise
            ? new PackageInventory(mise.Wrap(observer), mise)
            : new PackageInventory(observer, executables);

    /// <summary>Creates the inventory and the installer for <paramref name="configuration"/>, selecting the same programs for both.</summary>
    public async Task<(PackageInventory Inventory, SystemPackageInstaller Installer)> Installation(
        PackagesConfiguration configuration, CancellationToken cancellationToken)
    {
        var mise = await SelectMise(configuration, cancellationToken).ConfigureAwait(false);
        return mise is null
            ? (new PackageInventory(observer, executables), new SystemPackageInstaller(executables, installer, configuration.Installation, _startDirectory))
            : (new PackageInventory(mise.Wrap(observer), mise), new SystemPackageInstaller(mise, mise.Wrap(installer), configuration.Installation, _startDirectory));
    }

    private async Task<MisePackageTools?> SelectMise(PackagesConfiguration configuration, CancellationToken cancellationToken) =>
        configuration.Installation.NpmThroughMise && configuration.Packages.Managers.Contains(PackageManagerKind.Npm)
            ? await MisePackageTools.Select(executables, observer, _startDirectory, cancellationToken).ConfigureAwait(false)
            : null;
}
