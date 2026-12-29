using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Builds the phases of a declaration and the package tools that they share, for one host.</summary>
/// <param name="configuration">The declaration.</param>
/// <param name="host">The programs, directories, and downloads of the host.</param>
internal sealed class SetupPhases(PackagesConfiguration configuration, PackageSetupHost host)
{
    private readonly SudoProcessRunner _privileged = PackageElevation.Create(host.Installer);

    /// <summary>Creates the phases in the order in which they run.</summary>
    /// <param name="programs">The selected programs.</param>
    /// <param name="upgrades">Whether the observation of Homebrew also reads the available upgrades.</param>
    public SetupPhase[] Phases(PackagePrograms programs, HomebrewUpgradeCheck upgrades)
    {
        var setup = configuration.Setup;
        var observer = host.Observer;
        return
        [
            new(PackageSetupPhase.Sources, new AptSourceSetup(setup.AptSources, observer, _privileged, host.RepositoryRoot).Observe, Prepares: PackageManagerKind.Apt),
            new(PackageSetupPhase.Prerequisites, new AptPrerequisiteSetup(setup.AptPrerequisites, observer, Installer(programs)).Observe, Uses: PackageManagerKind.Apt),
            new(PackageSetupPhase.Remotes, new FlatpakRemoteSetup(setup.FlatpakRemotes, observer, _privileged, host.CreateClient).Observe, Prepares: PackageManagerKind.Flatpak),
            new(PackageSetupPhase.Connections, new SnapConnectionSetup(setup.SnapConnections, observer, _privileged).Observe, Uses: PackageManagerKind.Snap),
            new(PackageSetupPhase.Nix, new NixDaemonSetup(setup.Nix, host, _privileged).Observe),
            new(PackageSetupPhase.Tools, new MiseToolSetup(
                setup.MiseTools, programs, programs.Wrap(observer), programs.Wrap(host.Installer, changes: true), host.HomeDirectory).Observe),
            new(PackageSetupPhase.BeforePackages, Commands(SetupCommand.BeforePackages, programs).Observe),
            new(PackageSetupPhase.Homebrew, new HomebrewSetup(
                setup.Homebrew, configuration.Packages.For(PackageManagerKind.Brew), programs, programs.Wrap(observer), programs.Wrap(host.Installer, changes: true), upgrades).Observe,
                Prepares: PackageManagerKind.Brew),
            new(PackageSetupPhase.Modules, new PowerShellModuleSetup(
                setup.PowerShellModules, programs, programs.Wrap(observer), programs.Wrap(host.Installer, changes: true), host.HomeDirectory).Observe),
            new(PackageSetupPhase.AfterPackages, Commands(SetupCommand.AfterPackages, programs).Observe),
        ];
    }

    private SetupCommandSetup Commands(string phase, PackagePrograms programs) =>
        new([.. configuration.Setup.Commands.Where(command => command.Phase == phase)], programs, host);

    /// <summary>Makes <c>sudo</c> forget its cached credentials when a step, a package, or Homebrew used them since the last time.</summary>
    public async Task<Result> EndElevation(CancellationToken cancellationToken)
    {
        var ended = await PackageElevation.End(_privileged, host.Observer, cancellationToken).ConfigureAwait(false);
        return ended.IsSuccess && host.HomebrewSudo.MayHaveCredentials ? await host.HomebrewSudo.End(cancellationToken).ConfigureAwait(false) : ended;
    }

    /// <summary>Makes <c>sudo</c> forget the credentials that it still has after setup commands. Each command already ends its own, so this one repeats a failed end.</summary>
    public async Task<Result> EndCommands(CancellationToken cancellationToken) =>
        host.HomebrewSudo.MayHaveCredentials ? await host.HomebrewSudo.End(cancellationToken).ConfigureAwait(false) : Result.Ok();

    /// <summary>Makes <c>sudo</c> forget its cached credentials after work of a Homebrew that may start it. Another one cannot leave any.</summary>
    public async Task<Result> EndHomebrew(CancellationToken cancellationToken) =>
        configuration.Setup.Homebrew?.AllowSudo == true ? await host.HomebrewSudo.End(cancellationToken).ConfigureAwait(false) : Result.Ok();

    /// <summary>Gets the programs of the phases up to <see cref="PackageSetupPhase.Elevation"/>.</summary>
    public PackagePrograms SystemPrograms { get; } = PackagePrograms.System(host);

    /// <summary>Selects the unprivileged programs.</summary>
    public async Task<PackagePrograms> SelectPrograms(CancellationToken cancellationToken) => await PackagePrograms.Select(configuration, host, cancellationToken).ConfigureAwait(false);

    /// <summary>Creates the inventory of the declared packages. It accepts the agreement of a package source only for an apply run.</summary>
    public PackageInventory Inventory(PackagePrograms programs, bool acceptAgreements = false) => new(programs.Wrap(host.Observer), programs)
    {
        Unusable = programs.Problem,
        AcceptSourceAgreements = acceptAgreements,
    };

    /// <summary>Creates the installer of single packages.</summary>
    public SystemPackageInstaller Installer(PackagePrograms programs) => new(
        programs,
        programs.Wrap(host.Installer, changes: true),
        configuration.Installation,
        host.HomeDirectory,
        new AptDownloadInstall(configuration.Setup.AptDownloads, host.CreateClient),
        _privileged)
    {
        Casks = configuration.Setup.Homebrew?.Casks ?? [],
    };
}
