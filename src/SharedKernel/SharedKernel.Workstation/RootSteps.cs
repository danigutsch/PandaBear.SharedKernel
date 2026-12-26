using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Creates the steps that change the system through <c>sudo</c>.</summary>
/// <param name="configuration">The configuration.</param>
/// <param name="root">The absolute root of the repository.</param>
/// <param name="host">The host.</param>
/// <param name="apply">Whether the steps change the host.</param>
/// <param name="sudo">Runs the programs of root, or <see langword="null"/> while elevation is not allowed.</param>
internal sealed class RootSteps(WorkstationConfiguration configuration, string root, WorkstationHost host, bool apply, SudoProcessRunner? sudo)
{
    /// <summary>Creates the step of <c>wsl.conf</c>.</summary>
    public WslConfStep WslConf() => new(
        WorkstationSteps.Required(configuration.Wsl, "wsl"), host.RuntimeDirectory, host.Observer, Privileged("wsl-conf"))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Creates the step of <c>wsl.journal</c>.</summary>
    public WslJournalStep WslJournal() => new(
        WorkstationSteps.Required(configuration.Wsl, "wsl"), host.RuntimeDirectory, host.Observer, Privileged("wsl-journal"))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Creates the step of <c>account</c>.</summary>
    public AccountStep Account() => new(WorkstationSteps.Required(configuration.Account, "account"), host.Observer, Privileged("account"))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Creates the step of <c>systemFiles</c>.</summary>
    public SystemFilesStep SystemFiles() => new(
        WorkstationSteps.Required(configuration.SystemFiles, "systemFiles"), FilePaths.ResolveLinks(root), host.RuntimeDirectory, host.Observer, Privileged("system-files"))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Creates the step of <c>systemdDropIns</c>.</summary>
    public SystemdDropInsStep SystemdDropIns() => new(
        WorkstationSteps.Required(configuration.SystemdDropIns, "systemdDropIns"), host.RuntimeDirectory, host.Observer, Privileged("systemd-dropins"))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Creates the step of <c>markerFiles</c>.</summary>
    public MarkerFilesStep MarkerFiles() => new(
        WorkstationSteps.Required(configuration.MarkerFiles, "markerFiles"), host.RuntimeDirectory, host.Observer, Privileged("marker-files"))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Creates the step of <c>cpuPackages</c>.</summary>
    public CpuPackagesStep CpuPackages() => new(
        WorkstationSteps.Required(configuration.CpuPackages, "cpuPackages"), host.Observer, Privileged("cpu-packages"))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Creates the step of <c>ufw</c>.</summary>
    public UfwStep Ufw() => new(WorkstationSteps.Required(configuration.Ufw, "ufw"), Privileged("ufw", accountCanRead: false))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Creates the step of <c>sshListener</c>.</summary>
    /// <exception cref="InvalidOperationException">The section is for another account.</exception>
    public SshListenerStep SshListener()
    {
        var declaration = WorkstationSteps.Required(configuration.SshListener, "sshListener");

        // WHY: The keys that decide whether the server listens are those of the account that runs the command.
        return declaration.Account == host.Account
            ? new SshListenerStep(
                declaration, FilePaths.ResolveLinks(root), host.RequireHome(), host.RuntimeDirectory, host.Observer, Privileged("ssh-listener"))
            {
                SystemRoot = host.SystemRoot,
            }
            : throw new InvalidOperationException("sshListener.account must be the account that runs the command.");
    }

    /// <summary>Creates the step of <c>libvirtNetworks</c>.</summary>
    public LibvirtNetworksStep LibvirtNetworks() => new(
        WorkstationSteps.Required(configuration.LibvirtNetworks, "libvirtNetworks"), Privileged("libvirt-network"))
    {
        SystemRoot = host.SystemRoot,
    };

    /// <summary>Returns what runs the programs of root. Without <c>sudo</c>, a plan reads as the account where the account can read.</summary>
    /// <exception cref="InvalidOperationException">An apply may not elevate.</exception>
    private IProcessRunner Privileged(string name, bool accountCanRead = true) =>
        sudo is not null ? sudo
            : apply ? throw new InvalidOperationException($"{name} changes the host as root. Add --allow-elevation to allow sudo.")
            : accountCanRead ? host.Observer
            : new ElevationRequiredRunner(name);
}
