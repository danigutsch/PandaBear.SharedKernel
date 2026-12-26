using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Runs the step of every declared section in one fixed order: the home directory, the system, the session of the account, and Windows. A
/// section that fails or is blocked holds back only the sections that need it.
/// </summary>
public sealed class WorkstationConverge
{
    private const string Linux = "Linux";
    private const string Wsl = "a WSL distribution";
    private const string Windows = "Windows";

    private readonly string _root;
    private readonly WorkstationHost _host;

    /// <summary>Creates a run.</summary>
    /// <param name="root">The absolute root of the repository. The links in its own path are resolved, so that only links below it are refused.</param>
    /// <param name="host">The host.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public WorkstationConverge(string root, WorkstationHost host)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(host);
        _root = root;
        _host = host;
    }

    /// <summary>Gets whether the sections that change the system may use <c>sudo</c>. On Windows only an elevated process can make the changes that need it.</summary>
    public bool AllowElevation { get; init; }

    /// <summary>Gets the WSL distribution that <c>hyperVFirewall</c> is for. Without it that section is blocked.</summary>
    public string? Distribution { get; init; }

    /// <summary>
    /// Reads the configuration with <see cref="WorkstationConfiguration.ReadTrusted"/>, observes the declared sections and, when asked, applies
    /// what they plan. An apply that ends complete observes every section once more. The credentials of <c>sudo</c> are forgotten before a
    /// program of the account runs, and at the end, also after a failure or a cancellation.
    /// </summary>
    /// <param name="apply">Whether to change the host.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>What the run saw and did.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="InvalidOperationException">
    /// The configuration is missing or invalid, or another account can change it, and nothing ran. Or the run ended with an exception, and
    /// <c>sudo</c> may still have cached credentials.
    /// </exception>
    /// <exception cref="IOException">The configuration or a directory of it is a link or cannot be read. Nothing ran.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system cannot check who can change the configuration.</exception>
    public async Task<WorkstationConvergeReport> Run(bool apply, CancellationToken cancellationToken)
    {
        // WHY: A link to the root that changes after the check of the configuration would lead a later step to other files.
        var root = FilePaths.ResolveLinks(_root);
        var configuration = await WorkstationConfiguration.ReadTrusted(root, cancellationToken).ConfigureAwait(false);
        var isWsl = _host.IsLinux && await WslHost.IsWsl(_host.SystemRoot, cancellationToken).ConfigureAwait(false);

        // WHY: One runner for every step of root lets sudo forget the credentials of all of them. The variable matters only to the program that installs packages.
        SudoProcessRunner sudo = new(apply ? _host.Changer : _host.Observer, new Dictionary<string, string> { ["DEBIAN_FRONTEND"] = "noninteractive" })
        {
            NonInteractive = !apply,
        };
        WorkstationSteps steps = new(configuration, root, _host, apply, AllowElevation ? sudo : null);
        HomeFilesStep? homeFiles = null;
        ConvergeSection[] declared = [.. Sections(configuration, steps, () => homeFiles = steps.HomeFiles(), sudo)];
        ConvergeSection[] present = [.. declared.Where(IsForHost)];
        string[] names = [.. present.Select(static section => section.Name)];
        ConvergenceRun converge = new([.. present.Select(section => section.Among(names))]);
        ConvergenceReport report;
        ConvergenceReport? verification = null;
        try
        {
            report = await converge.Run(apply, (name, _) => present.Any(section => section.Name == name && section.MayElevate), cancellationToken).ConfigureAwait(false);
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
            .. DocumentSections(configuration).Select(static name => NotRun(name, "a decrypted document")),
        ];
        return new WorkstationConvergeReport(report, verification, notes, failure);

        bool IsForHost(ConvergeSection section) => section.Platform switch
        {
            Linux => _host.IsLinux,
            Wsl => isWsl,
            Windows => _host.IsWindows,
            _ => true,
        };
    }

    private static string NotRun(string name, string need) => $"{name}: not run by converge, because it needs {need}";

    private async Task<string?> Forget(SudoProcessRunner sudo, CancellationToken cancellationToken) =>
        await sudo.Forget(_host.Observer, cancellationToken).ConfigureAwait(false) is { } failure
            ? $"{failure} The credentials of sudo can still be cached. Run sudo -k."
            : null;

    /// <summary>Returns the declared sections in the order in which they run.</summary>
    private IEnumerable<ConvergeSection> Sections(
        WorkstationConfiguration configuration, WorkstationSteps steps, Func<IConvergenceStep> homeFiles, SudoProcessRunner sudo)
    {
        (bool IsDeclared, ConvergeSection Section)[] sections =
        [
            (configuration.HomeFiles is not null, OfAccount("home-files", homeFiles, null)),
            (configuration.Wsl is { Conf.Count: > 0 }, OfRoot("wsl-conf", steps.WslConf, Wsl)),
            (configuration.Wsl is { Journal.Count: > 0 }, OfRoot("wsl-journal", steps.WslJournal, Wsl)),
            (configuration.Account is not null, OfRoot("account", steps.Account)),
            (configuration.SystemFiles is not null, OfRoot("system-files", steps.SystemFiles)),
            (configuration.SystemdDropIns is not null, OfRoot("systemd-dropins", steps.SystemdDropIns)),
            (configuration.MarkerFiles is not null, OfRoot("marker-files", steps.MarkerFiles)),
            (configuration.CpuPackages is not null, OfRoot("cpu-packages", steps.CpuPackages)),
            (configuration.Ufw is not null, OfRoot("ufw", steps.Ufw)),
            (configuration.SshListener is not null, OfRoot("ssh-listener", steps.SshListener, Linux, "wsl-conf")),
            (configuration.LibvirtNetworks is not null, OfRoot("libvirt-network", steps.LibvirtNetworks)),
            (configuration.Dconf is not null, OfAccount("dconf", steps.Dconf, Linux)),
            (configuration.UserUnits is not null, OfAccount("units", steps.UserUnits, Linux, "home-files")),
            (configuration.Engine?.Server is not null, OfAccount("engine-server", steps.EngineServer, Linux)),
            (configuration.Engine?.Client is not null, OfAccount("engine-client", steps.EngineClient, null)),
            (configuration.AcPower is not null, OfWindows("power", steps.AcPower)),
            (configuration.HyperVFirewall is not null, OfWindows("hyperv-firewall", () => HyperVFirewall(steps))),
        ];
        return sections.Where(static entry => entry.IsDeclared).Select(static entry => entry.Section);

        ConvergeSection OfRoot(string name, Func<IConvergenceStep> create, string platform = Linux, params string[] requires) =>
            new(name, create) { Platform = platform, MayElevate = AllowElevation, Requires = requires };

        ConvergeSection OfWindows(string name, Func<IConvergenceStep> create) => new(name, create) { Platform = Windows, MayElevate = _host.IsElevated };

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

    private static IEnumerable<string> DocumentSections(WorkstationConfiguration configuration)
    {
        (bool IsDeclared, string Name)[] sections =
        [
            (configuration.PrivateFiles is not null, "private-files"),
            (configuration.SshClient is not null, "ssh-client"),
            (configuration.AuthorizedKeys is not null, "authorized-keys"),
        ];
        return sections.Where(static section => section.IsDeclared).Select(static section => section.Name);
    }
}
