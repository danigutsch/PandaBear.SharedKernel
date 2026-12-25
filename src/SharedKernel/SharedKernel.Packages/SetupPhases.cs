namespace SharedKernel.Packages;

/// <summary>Builds the phases of a declaration and the package tools that they share, for one host.</summary>
/// <param name="configuration">The declaration.</param>
/// <param name="host">The programs, directories, and downloads of the host.</param>
internal sealed class SetupPhases(PackagesConfiguration configuration, PackageSetupHost host)
{
    private readonly SudoProcessRunner _privileged = new(host.Installer);

    /// <summary>Creates the phases in the order in which they run. The connections, which need the packages, are the last.</summary>
    public SetupPhase[] Phases(PackagePrograms programs)
    {
        var setup = configuration.Setup;
        var observer = host.Observer;
        return
        [
            new(PackageSetupPhase.Sources, new AptSourceSetup(setup.AptSources, observer, _privileged, host.RepositoryRoot).Observe, Prepares: PackageManagerKind.Apt),
            new(PackageSetupPhase.Prerequisites, new AptPrerequisiteSetup(setup.AptPrerequisites, observer, Installer(programs)).Observe, Uses: PackageManagerKind.Apt),
            new(PackageSetupPhase.Remotes, new FlatpakRemoteSetup(setup.FlatpakRemotes, observer, _privileged).Observe, Prepares: PackageManagerKind.Flatpak),
            new(PackageSetupPhase.Tools, new MiseToolSetup(
                setup.MiseTools, programs, programs.Wrap(observer), programs.Wrap(host.Installer), host.HomeDirectory).Observe),
            new(PackageSetupPhase.Connections, new SnapConnectionSetup(setup.SnapConnections, observer, _privileged).Observe),
        ];
    }

    /// <summary>Selects the unprivileged programs.</summary>
    public async Task<PackagePrograms> SelectPrograms(CancellationToken cancellationToken) => await PackagePrograms.Select(
        configuration, host.Executables, host.Observer, host.HomeDirectory, cancellationToken).ConfigureAwait(false);

    /// <summary>Creates the inventory of the declared packages.</summary>
    public PackageInventory Inventory(PackagePrograms programs) => new(programs.Wrap(host.Observer), programs);

    /// <summary>Creates the installer of single packages.</summary>
    public SystemPackageInstaller Installer(PackagePrograms programs) => new(
        programs,
        programs.Wrap(host.Installer),
        configuration.Installation,
        host.HomeDirectory,
        new AptDownloadInstall(configuration.Setup.AptDownloads, host.CreateClient));
}
