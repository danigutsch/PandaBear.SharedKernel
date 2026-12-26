using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Runs the step of every declared section in one fixed order: the home directory, the system, the session of the account, and Windows. A
/// section that fails or is blocked holds back only the sections that need it.
/// </summary>
public sealed class WorkstationConverge
{
    private const string Linux = "Linux";
    private const string Windows = "Windows";

    private readonly WorkstationConfiguration _configuration;
    private readonly string _root;
    private readonly WorkstationHost _host;

    /// <summary>Creates a run.</summary>
    /// <param name="configuration">The configuration. It must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on it.</param>
    /// <param name="root">The absolute root of the repository.</param>
    /// <param name="host">The host.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public WorkstationConverge(WorkstationConfiguration configuration, string root, WorkstationHost host)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(host);
        _configuration = configuration;
        _root = root;
        _host = host;
    }

    /// <summary>Gets whether the sections that change the system may use <c>sudo</c>. On Windows only an elevated process can make the changes that need it.</summary>
    public bool AllowElevation { get; init; }

    /// <summary>Gets the WSL distribution that <c>hyperVFirewall</c> is for. Without it that section is blocked.</summary>
    public string? Distribution { get; init; }

    /// <summary>
    /// Observes the declared sections and, when asked, applies what they plan. An apply that ends complete observes every section once more. The
    /// credentials of <c>sudo</c> are forgotten before a program of the account runs, and at the end, also after a failure or a cancellation.
    /// </summary>
    /// <param name="apply">Whether to change the host.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>What the run saw and did.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="InvalidOperationException">The run ended with an exception, and <c>sudo</c> may still have cached credentials.</exception>
    public async Task<WorkstationConvergeReport> Run(bool apply, CancellationToken cancellationToken)
    {
        SudoProcessRunner sudo = new(apply ? _host.Changer : _host.Observer, new Dictionary<string, string> { ["DEBIAN_FRONTEND"] = "noninteractive" })
        {
            NonInteractive = !apply,
        };
        WorkstationSteps steps = new(_configuration, _root, _host, apply, AllowElevation ? sudo : null);
        HomeFilesStep? homeFiles = null;
        ConvergeSection[] declared = [.. Sections(steps, () => homeFiles = steps.HomeFiles(), sudo)];
        ConvergeSection[] present = [.. declared.Where(IsForHost)];
        string[] names = [.. present.Select(static section => section.Name)];
        ConvergenceRun converge = new([.. present.Select(section => section.Among(names))]);
        ConvergenceReport report;
        ConvergenceReport? verification = null;
        try
        {
            report = await converge.Run(apply, (_, _) => _host.IsWindows ? _host.IsElevated : AllowElevation, cancellationToken).ConfigureAwait(false);
            if (apply && report.IsComplete)
            {
                verification = await converge.Run(cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            if (await Forget(sudo, CancellationToken.None).ConfigureAwait(false) is { } remaining)
            {
                throw new InvalidOperationException(remaining, exception);
            }

            throw;
        }

        // WHY: The canceled token of an interrupted run would leave the credentials in place.
        var failure = await Forget(sudo, CancellationToken.None).ConfigureAwait(false);
        string[] notes =
        [
            .. (homeFiles?.Notes ?? []).Select(note => $"{homeFiles!.Name}: note: {note}"),
            .. declared.Where(section => !IsForHost(section)).Select(static section => NotRun(section.Name, section.Platform!)),
            .. DocumentSections().Select(static name => NotRun(name, "a decrypted document")),
        ];
        return new WorkstationConvergeReport(report, verification, notes, failure);
    }

    private static string NotRun(string name, string need) => $"{name}: not run by converge, because it needs {need}";

    private async Task<string?> Forget(SudoProcessRunner sudo, CancellationToken cancellationToken) =>
        await sudo.Forget(_host.Observer, cancellationToken).ConfigureAwait(false) is { } failure
            ? $"{failure} The credentials of sudo can still be cached. Run sudo -k."
            : null;

    private bool IsForHost(ConvergeSection section) => section.Platform switch
    {
        Linux => _host.IsLinux,
        Windows => _host.IsWindows,
        _ => true,
    };

    /// <summary>Returns the declared sections in the order in which they run.</summary>
    private IEnumerable<ConvergeSection> Sections(WorkstationSteps steps, Func<IConvergenceStep> homeFiles, SudoProcessRunner sudo)
    {
        (bool IsDeclared, ConvergeSection Section)[] sections =
        [
            (_configuration.HomeFiles is not null, OfAccount("home-files", homeFiles, null)),
            (_configuration.Wsl is { Conf.Count: > 0 }, OfRoot("wsl-conf", steps.WslConf)),
            (_configuration.Wsl is { Journal.Count: > 0 }, OfRoot("wsl-journal", steps.WslJournal)),
            (_configuration.Account is not null, OfRoot("account", steps.Account)),
            (_configuration.SystemFiles is not null, OfRoot("system-files", steps.SystemFiles)),
            (_configuration.SystemdDropIns is not null, OfRoot("systemd-dropins", steps.SystemdDropIns)),
            (_configuration.MarkerFiles is not null, OfRoot("marker-files", steps.MarkerFiles)),
            (_configuration.CpuPackages is not null, OfRoot("cpu-packages", steps.CpuPackages)),
            (_configuration.Ufw is not null, OfRoot("ufw", steps.Ufw)),
            (_configuration.SshListener is not null, OfRoot("ssh-listener", steps.SshListener, "wsl-conf", "wsl-journal")),
            (_configuration.LibvirtNetworks is not null, OfRoot("libvirt-network", steps.LibvirtNetworks)),
            (_configuration.Dconf is not null, OfAccount("dconf", steps.Dconf, Linux)),
            (_configuration.UserUnits is not null, OfAccount("units", steps.UserUnits, Linux, "home-files")),
            (_configuration.Engine?.Server is not null, OfAccount("engine-server", steps.EngineServer, Linux)),
            (_configuration.Engine?.Client is not null, OfAccount("engine-client", steps.EngineClient, null)),
            (_configuration.AcPower is not null, OfAccount("power", steps.AcPower, Windows)),
            (_configuration.HyperVFirewall is not null, OfAccount("hyperv-firewall", () => HyperVFirewall(steps), Windows)),
        ];
        return sections.Where(static entry => entry.IsDeclared).Select(static entry => entry.Section);

        static ConvergeSection OfRoot(string name, Func<IConvergenceStep> create, params string[] requires) =>
            new(name, create) { Platform = Linux, Requires = requires };

        // WHY: A program that the account can replace, such as podman on PATH, could elevate with the credentials that sudo still has.
        ConvergeSection OfAccount(string name, Func<IConvergenceStep> create, string? platform, params string[] requires) => new(name, create)
        {
            Platform = platform,
            Requires = requires,
            Prepare = async cancellationToken =>
            {
                if (await Forget(sudo, cancellationToken).ConfigureAwait(false) is { } failure)
                {
                    throw new InvalidOperationException(failure);
                }
            },
        };
    }

    private IConvergenceStep HyperVFirewall(WorkstationSteps steps) => Distribution is { } distribution
        ? steps.HyperVFirewall(distribution)
        : throw new InvalidOperationException("The rules are for one WSL distribution. Name it with --distribution.");

    private IEnumerable<string> DocumentSections()
    {
        (bool IsDeclared, string Name)[] sections =
        [
            (_configuration.PrivateFiles is not null, "private-files"),
            (_configuration.SshClient is not null, "ssh-client"),
            (_configuration.AuthorizedKeys is not null, "authorized-keys"),
        ];
        return sections.Where(static section => section.IsDeclared).Select(static section => section.Name);
    }
}
