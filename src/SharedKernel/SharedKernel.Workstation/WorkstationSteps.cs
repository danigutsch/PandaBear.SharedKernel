using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Creates the step of each section of a configuration for one host. Each method throws an <see cref="InvalidOperationException"/> when the
/// configuration has no such section, or the host or the account cannot run the step.
/// </summary>
/// <remarks>
/// It cannot tell who can change the configuration, and root acts on several sections. The caller must get the configuration from
/// <see cref="WorkstationConfiguration.ReadTrusted"/>. <see cref="WorkstationConverge"/> reads it that way by itself.
/// </remarks>
public sealed class WorkstationSteps
{
    private readonly WorkstationConfiguration _configuration;
    private readonly string _root;
    private readonly WorkstationHost _host;
    private readonly bool _apply;
    private readonly SudoProcessRunner? _sudo;

    /// <summary>Creates the steps of a plan or an apply.</summary>
    /// <param name="configuration">The configuration. It must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, which nothing here checks.</param>
    /// <param name="root">
    /// The absolute root of the repository, with its symbolic links resolved by the caller: the same path that the configuration was read from.
    /// A step refuses a source below a path that still has a link.
    /// </param>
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
        _sudo = sudo;
    }

    /// <summary>Creates the step of <c>homeFiles</c>.</summary>
    /// <param name="assets">
    /// The absolute directory of the sources, or <see langword="null"/> for the root. The links in the path of the directory are resolved, so
    /// that only links below it are refused.
    /// </param>
    public HomeFilesStep HomeFiles(string? assets = null) => new(
        Required(_configuration.HomeFiles, "homeFiles"), assets is null ? _root : FilePaths.ResolveLinks(assets), _host.RequireHome());

    /// <summary>Creates the step of <c>wsl.conf</c>.</summary>
    public IConvergenceStep WslConf() => new WslConfStep(
        Required(_configuration.Wsl, "wsl"), _host.RuntimeDirectory, _host.Observer, Privileged("wsl-conf"))
    {
        SystemRoot = _host.SystemRoot,
    };

    /// <summary>Creates the step of <c>wsl.journal</c>.</summary>
    public IConvergenceStep WslJournal() => new WslJournalStep(
        Required(_configuration.Wsl, "wsl"), _host.RuntimeDirectory, _host.Observer, Privileged("wsl-journal"))
    {
        SystemRoot = _host.SystemRoot,
    };

    /// <summary>Creates the step of <c>account</c>.</summary>
    public IConvergenceStep Account() => new AccountStep(
        Required(_configuration.Account, "account"), _host.Observer, Privileged("account"))
    {
        SystemRoot = _host.SystemRoot,
    };

    /// <summary>Creates the step of <c>systemFiles</c>. It refuses a source that <c>homeFiles</c> or <c>privateFiles</c> writes.</summary>
    public IConvergenceStep SystemFiles()
    {
        var declaration = Required(_configuration.SystemFiles, "systemFiles");
        RequireOwnSources("systemFiles", declaration.Files.Select(static file => file.Source));
        return new SystemFilesStep(declaration, _root, _host.RuntimeDirectory, _host.Observer, Privileged("system-files"))
        {
            SystemRoot = _host.SystemRoot,
        };
    }

    /// <summary>Creates the step of <c>systemdDropIns</c>.</summary>
    public IConvergenceStep SystemdDropIns() => new SystemdDropInsStep(
        Required(_configuration.SystemdDropIns, "systemdDropIns"), _host.RuntimeDirectory, _host.Observer, Privileged("systemd-dropins"))
    {
        SystemRoot = _host.SystemRoot,
    };

    /// <summary>Creates the step of <c>markerFiles</c>.</summary>
    public IConvergenceStep MarkerFiles() => new MarkerFilesStep(
        Required(_configuration.MarkerFiles, "markerFiles"), _host.RuntimeDirectory, _host.Observer, Privileged("marker-files"))
    {
        SystemRoot = _host.SystemRoot,
    };

    /// <summary>
    /// Creates the step of <c>cpuPackages</c>. The <c>sudo</c> of an apply needs <c>DEBIAN_FRONTEND</c> with the value <c>noninteractive</c>,
    /// which <see cref="WorkstationConverge"/> sets for the programs of every step that runs as root.
    /// </summary>
    public IConvergenceStep CpuPackages() => new CpuPackagesStep(
        Required(_configuration.CpuPackages, "cpuPackages"), _host.Observer, Privileged("cpu-packages"))
    {
        SystemRoot = _host.SystemRoot,
    };

    /// <summary>Creates the step of <c>ufw</c>.</summary>
    public IConvergenceStep Ufw() => new UfwStep(
        Required(_configuration.Ufw, "ufw"), Privileged("ufw", accountCanRead: false))
    {
        SystemRoot = _host.SystemRoot,
    };

    /// <summary>Creates the step of <c>sshListener</c>.</summary>
    /// <exception cref="InvalidOperationException">
    /// The section is for another account, <c>homeFiles</c> or <c>privateFiles</c> writes its <c>hardening</c> file, or the configuration has no such section.
    /// </exception>
    public IConvergenceStep SshListener()
    {
        var declaration = Required(_configuration.SshListener, "sshListener");
        RequireOwnSources("sshListener", [declaration.Hardening]);

        // WHY: The keys that decide whether the server listens are those of the account that runs the command.
        return declaration.Account == _host.Account
            ? new SshListenerStep(
                declaration, _root, _host.RequireHome(), _host.RuntimeDirectory, _host.Observer, Privileged("ssh-listener"))
            {
                SystemRoot = _host.SystemRoot,
            }
            : throw new InvalidOperationException("sshListener.account must be the account that runs the command.");
    }

    /// <summary>Creates the step of <c>libvirtNetworks</c>.</summary>
    public IConvergenceStep LibvirtNetworks() => new LibvirtNetworksStep(
        Required(_configuration.LibvirtNetworks, "libvirtNetworks"), Privileged("libvirt-network"))
    {
        SystemRoot = _host.SystemRoot,
    };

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

    private IProcessRunner Runner => _apply ? _host.Changer : _host.Observer;

    private static T Required<T>(T? section, string name)
        where T : class =>
        section ?? throw new InvalidOperationException($"{WorkstationConfiguration.RelativePath} has no {name} section, which this command needs.");

    /// <summary>
    /// Checks that <c>homeFiles</c> and <c>privateFiles</c> write no file that root installs, because nothing checks who can change what they write.
    /// </summary>
    /// <param name="section">The section whose files root installs.</param>
    /// <param name="sources">The files, as paths below the root.</param>
    /// <exception cref="InvalidOperationException">One of them writes such a file.</exception>
    private void RequireOwnSources(string section, IEnumerable<string> sources)
    {
        // WHY: Without a home directory these sections write nothing.
        if (!Path.IsPathFullyQualified(_host.Home))
        {
            return;
        }

        var privateFiles = _configuration.PrivateFiles;
        (string Section, string Target)[] written =
        [
            .. (_configuration.HomeFiles?.Targets ?? []).Select(static target => ("homeFiles", target)),
            .. privateFiles is null ? [] : privateFiles.Targets.Append(privateFiles.Receipt).Select(static target => ("privateFiles", target)),
        ];
        foreach (var source in sources)
        {
            var path = Path.Join(_root, source);
            if (written.FirstOrDefault(entry => FilePaths.MayNameSameFile(Path.Join(_host.Home, entry.Target), path)).Section is { } writer)
            {
                throw new InvalidOperationException($"{writer} writes {source}, which is a source of {section}. Root installs only what the repository itself holds.");
            }
        }
    }

    /// <summary>Returns what runs the programs of root. Without <c>sudo</c>, a plan reads as the account where the account can read.</summary>
    /// <exception cref="InvalidOperationException">An apply may not elevate.</exception>
    private IProcessRunner Privileged(string name, bool accountCanRead = true) =>
        _sudo is not null ? _sudo
            : _apply ? throw new InvalidOperationException($"{name} changes the host as root. Add --allow-elevation to allow sudo.")
            : accountCanRead ? _host.Observer
            : new ElevationRequiredRunner(name);
}
