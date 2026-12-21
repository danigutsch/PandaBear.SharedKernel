using SharedKernel.Processes;

namespace SharedKernel.Packages.Tool;

/// <summary>The programs of this host, and how a declaration wants them selected.</summary>
internal sealed class PackageHost(IExecutableResolver executables, IProcessRunner observer, IProcessRunner installer, string homeDirectory)
{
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
            ? (new PackageInventory(observer, executables), new SystemPackageInstaller(executables, installer, configuration.Installation, homeDirectory))
            : (new PackageInventory(mise.Wrap(observer), mise), new SystemPackageInstaller(mise, mise.Wrap(installer), configuration.Installation, homeDirectory));
    }

    private async Task<MisePackageTools?> SelectMise(PackagesConfiguration configuration, CancellationToken cancellationToken) =>
        configuration.Installation.NpmThroughMise && configuration.Packages.Managers.Contains(PackageManagerKind.Npm)
            ? await MisePackageTools.Select(executables, observer, homeDirectory, cancellationToken).ConfigureAwait(false)
            : null;
}
