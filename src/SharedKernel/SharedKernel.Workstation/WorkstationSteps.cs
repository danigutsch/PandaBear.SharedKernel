using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Creates the step of each section of a configuration for one host. Each method throws an <see cref="InvalidOperationException"/> when the
/// configuration has no such section, or the host or the account cannot run the step.
/// </summary>
public sealed class WorkstationSteps
{
    private readonly WorkstationConfiguration _configuration;
    private readonly string _root;
    private readonly WorkstationHost _host;
    private readonly bool _apply;
    private readonly RootSteps _rootSteps;

    /// <summary>Creates the steps of a plan or an apply.</summary>
    /// <param name="configuration">The configuration, from <see cref="WorkstationConfiguration.ReadTrusted"/>.</param>
    /// <param name="root">The absolute root of the repository.</param>
    /// <param name="host">The host.</param>
    /// <param name="apply">Whether the steps change the host.</param>
    /// <param name="sudo">
    /// Runs the programs of root, or <see langword="null"/> when elevation is not allowed: a plan then reads as the account, and the steps that
    /// change the system refuse an apply. The caller ends the elevation with <see cref="SudoProcessRunner.Forget"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public WorkstationSteps(WorkstationConfiguration configuration, string root, WorkstationHost host, bool apply, SudoProcessRunner? sudo)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(host);
        _configuration = configuration;
        _root = root;
        _host = host;
        _apply = apply;
        _rootSteps = new RootSteps(configuration, root, host, apply, sudo);
    }

    /// <summary>Creates the step of <c>homeFiles</c>.</summary>
    /// <param name="assets">
    /// The absolute directory of the sources, or <see langword="null"/> for the root. The links in its own path are resolved, so that only links
    /// below it are refused.
    /// </param>
    public HomeFilesStep HomeFiles(string? assets = null) => new(
        Required(_configuration.HomeFiles, "homeFiles"), FilePaths.ResolveLinks(assets ?? _root), _host.RequireHome());

    /// <summary>Creates the step of <c>wsl.conf</c>.</summary>
    public IConvergenceStep WslConf() => _rootSteps.WslConf();

    /// <summary>Creates the step of <c>wsl.journal</c>.</summary>
    public IConvergenceStep WslJournal() => _rootSteps.WslJournal();

    /// <summary>Creates the step of <c>account</c>.</summary>
    public IConvergenceStep Account() => _rootSteps.Account();

    /// <summary>Creates the step of <c>systemFiles</c>.</summary>
    public IConvergenceStep SystemFiles() => _rootSteps.SystemFiles();

    /// <summary>Creates the step of <c>systemdDropIns</c>.</summary>
    public IConvergenceStep SystemdDropIns() => _rootSteps.SystemdDropIns();

    /// <summary>Creates the step of <c>markerFiles</c>.</summary>
    public IConvergenceStep MarkerFiles() => _rootSteps.MarkerFiles();

    /// <summary>Creates the step of <c>cpuPackages</c>. The <c>sudo</c> of an apply needs <c>DEBIAN_FRONTEND</c> with the value <c>noninteractive</c>.</summary>
    public IConvergenceStep CpuPackages() => _rootSteps.CpuPackages();

    /// <summary>Creates the step of <c>ufw</c>.</summary>
    public IConvergenceStep Ufw() => _rootSteps.Ufw();

    /// <summary>Creates the step of <c>sshListener</c>.</summary>
    public IConvergenceStep SshListener() => _rootSteps.SshListener();

    /// <summary>Creates the step of <c>libvirtNetworks</c>.</summary>
    public IConvergenceStep LibvirtNetworks() => _rootSteps.LibvirtNetworks();

    /// <summary>Creates the step of <c>dconf</c>.</summary>
    /// <exception cref="InvalidOperationException">The process has administrator rights, or the configuration has no such section.</exception>
    public IConvergenceStep Dconf()
    {
        var declaration = Required(_configuration.Dconf, "dconf");

        // WHY: What root writes would belong to root.
        return _host.IsElevated
            ? throw new InvalidOperationException("This command changes what belongs to your account. Run it without administrator rights.")
            : new DconfStep(declaration, Runner) { SystemRoot = _host.SystemRoot };
    }

    /// <summary>Creates the step of <c>userUnits</c>.</summary>
    public IConvergenceStep UserUnits() => new UserUnitsStep(Required(_configuration.UserUnits, "userUnits"), Runner);

    /// <summary>Creates the step of <c>engine.server</c>.</summary>
    public IConvergenceStep EngineServer() => new EngineServerStep(
        Required(_configuration.Engine?.Server, "engine.server"), _host.RuntimeDirectory, _host.Observer);

    /// <summary>Creates the step of <c>engine.client</c>.</summary>
    public IConvergenceStep EngineClient() => new EngineClientStep(
        Required(_configuration.Engine?.Client, "engine.client"), _host.RequireHome(), _host.FindPodman(), _host.Observer)
    {
        SystemRoot = _host.SystemRoot,
    };

    /// <summary>Creates the step of <c>acPower</c>.</summary>
    public IConvergenceStep AcPower()
    {
        var declaration = Required(_configuration.AcPower, "acPower");
        return new AcPowerStep(declaration, _host.OpenPowerStore(declaration.MarkerKey));
    }

    /// <summary>Creates the step of <c>hyperVFirewall</c>.</summary>
    /// <param name="distribution">The WSL distribution that the rules are for.</param>
    public IConvergenceStep HyperVFirewall(string distribution)
    {
        var declaration = Required(_configuration.HyperVFirewall, "hyperVFirewall");
        return _host.AssignedAddresses is { } assigned
            ? new HyperVFirewallStep(declaration, distribution, _host.Observer) { AssignedAddresses = assigned }
            : new HyperVFirewallStep(declaration, distribution, _host.Observer);
    }

    /// <summary>Returns a section of the configuration.</summary>
    /// <exception cref="InvalidOperationException">The configuration has no such section.</exception>
    internal static T Required<T>(T? section, string name)
        where T : class =>
        section ?? throw new InvalidOperationException($"{WorkstationConfiguration.RelativePath} has no {name} section, which this command needs.");

    private IProcessRunner Runner => _apply ? _host.Changer : _host.Observer;
}
