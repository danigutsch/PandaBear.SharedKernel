using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Runs the step of every declared section in one fixed order: the documents, the home directory, the programs, the system, the session of the account, and Windows. A
/// section that fails or is blocked holds back only the sections that need it.
/// </summary>
public sealed class WorkstationConverge
{
    private const string Linux = "Linux";
    private const string Wsl = "a WSL distribution";
    private const string Windows = "Windows";
    private const string LinuxOrWindows = "Linux or Windows";
    private const string LinuxOrMacOS = "Linux or macOS";
    private const string Packages = "packages";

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
    /// Gets the name of the device that <c>authorizedKeys</c> is for. The run needs it when that section has a document, and refuses the document
    /// of another device.
    /// </summary>
    public string? Device { get; init; }

    /// <summary>
    /// Gets what reads the declared documents of the sections that take part, or <see langword="null"/> when nobody can decrypt; those sections
    /// do not run then. It gets the declaration and whether the run is an apply, and runs once, before the first observation, so that a document
    /// that cannot be read or decrypted leaves the host as it is. For a plan it returns documents without content and decrypts nothing. The run
    /// disposes the result after the check that follows an apply, also after a failure or a cancellation.
    /// </summary>
    public Func<DocumentsDeclaration, bool, CancellationToken, Task<ConvergeDocuments>>? ReadDocuments { get; init; }

    /// <summary>
    /// Gets the steps of the caller that install programs. They run in this order after the home directory and the settings of WSL and before
    /// the sections that change the system, and <c>sudo</c> has no credentials when one is observed. <see langword="null"/> as the requirements
    /// of such a step means that it needs none. When a step is named <c>packages</c>, the sections of root after it, <c>dconf</c> and
    /// <c>userUnits</c> need it.
    /// </summary>
    public IReadOnlyList<IConvergenceStep> PackageSteps { get; init; } = [];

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
    /// The configuration is missing or invalid, or another account can change it, or a document is missing, not valid, or for another device, and
    /// nothing ran. Or the run ended with an exception, and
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
        using var documents = await DocumentSteps.Read(this, configuration, _host, apply, cancellationToken).ConfigureAwait(false);
        ConvergeSection[] declared = [.. Sections(configuration, steps, documents, () => homeFiles = steps.HomeFiles(), sudo)];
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
            .. WithoutDocument(configuration).Select(static name => NotRun(name, "a decrypted document")),
        ];
        return new WorkstationConvergeReport(report, verification, notes, failure, apply ? [] : DocumentSteps.NotCompared(report));

        bool IsForHost(ConvergeSection section) => section.Platform switch
        {
            Linux => _host.IsLinux,
            Wsl => isWsl,
            Windows => _host.IsWindows,
            LinuxOrWindows => _host.IsLinux || _host.IsWindows,
            LinuxOrMacOS => !_host.IsWindows,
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
        WorkstationConfiguration configuration, WorkstationSteps steps, DocumentSteps documents, Func<IConvergenceStep> homeFiles, SudoProcessRunner sudo)
    {
        var (privateFiles, sshClient, authorizedKeys) = Documented(configuration);
        (bool IsDeclared, ConvergeSection Section)[] sections =
        [
            (privateFiles, OfAccount(DocumentSteps.PrivateFilesName, () => documents.PrivateFiles!, LinuxOrWindows)),
            (sshClient, OfAccount(DocumentSteps.SshClientName, () => documents.SshClient!, LinuxOrMacOS)),
            (authorizedKeys, OfAccount(DocumentSteps.AuthorizedKeysName, () => documents.AuthorizedKeys!, Linux)),
            (configuration.HomeFiles is not null, OfAccount("home-files", homeFiles, null)),
            (configuration.Wsl is { Conf.Count: > 0 }, OfRoot("wsl-conf", steps.WslConf, Wsl)),
            (configuration.Wsl is { Journal.Count: > 0 }, OfRoot("wsl-journal", steps.WslJournal, Wsl)),
            .. PackageSteps.Select(step => (true, OfPackages(step))),
            (configuration.Account is not null, OfRoot("account", steps.Account, Linux, Packages)),
            (configuration.SystemFiles is not null, OfRoot("system-files", steps.SystemFiles, Linux, Packages)),
            (configuration.SystemdDropIns is not null, OfRoot("systemd-dropins", steps.SystemdDropIns, Linux, Packages)),
            (configuration.MarkerFiles is not null, OfRoot("marker-files", steps.MarkerFiles, Linux, Packages)),
            (configuration.CpuPackages is not null, OfRoot("cpu-packages", steps.CpuPackages, Linux, Packages)),
            (configuration.Ufw is not null, OfRoot("ufw", steps.Ufw, Linux, Packages)),
            (configuration.SshListener is not null, OfRoot("ssh-listener", steps.SshListener, Linux, "wsl-conf", Packages)),
            (configuration.LibvirtNetworks is not null, OfRoot("libvirt-network", steps.LibvirtNetworks, Linux, Packages)),
            (configuration.Dconf is not null, OfAccount("dconf", steps.Dconf, Linux, Packages)),
            (configuration.UserUnits is not null, OfAccount("units", steps.UserUnits, Linux, "home-files", Packages)),
            (configuration.Engine?.Server is not null, OfAccount("engine-server", steps.EngineServer, Linux)),
            (configuration.Engine?.Client is not null, OfAccount("engine-client", steps.EngineClient, null)),
            (configuration.AcPower is not null, OfWindows("power", steps.AcPower)),
            (configuration.HyperVFirewall is not null, OfWindows("hyperv-firewall", () => HyperVFirewall(steps))),
        ];
        return sections.Where(static entry => entry.IsDeclared).Select(static entry => entry.Section);

        ConvergeSection OfRoot(string name, Func<IConvergenceStep> create, string platform, params string[] requires) =>
            new(name, create) { Platform = platform, MayElevate = AllowElevation, Requires = requires };

        ConvergeSection OfWindows(string name, Func<IConvergenceStep> create) => new(name, create) { Platform = Windows, MayElevate = _host.IsElevated };

        // WHY: The steps start programs of the account, and authorize sudo themselves.
        ConvergeSection OfPackages(IConvergenceStep step) =>
            new(step.Name, () => step) { Requires = step.Requires ?? [], MayElevate = AllowElevation, Prepare = ForgetFirst };

        ConvergeSection OfAccount(string name, Func<IConvergenceStep> create, string? platform, params string[] requires) => new(name, create)
        {
            Platform = platform,
            Requires = requires,
            Prepare = ForgetFirst,
        };

        // WHY: A program that the account can replace, such as podman on PATH, could elevate with the credentials that sudo still has.
        async Task ForgetFirst(CancellationToken cancellationToken)
        {
            if (await Forget(sudo, cancellationToken).ConfigureAwait(false) is { } failure)
            {
                throw new InvalidOperationException(failure);
            }
        }
    }

    private IConvergenceStep HyperVFirewall(WorkstationSteps steps) => Distribution is { } distribution
        ? steps.HyperVFirewall(distribution)
        : throw new InvalidOperationException("The rules are for one WSL distribution. Name it with --distribution.");

    /// <summary>Returns which sections are declared together with their document and can be read.</summary>
    private (bool PrivateFiles, bool SshClient, bool AuthorizedKeys) Documented(WorkstationConfiguration configuration) => (
        configuration.PrivateFiles is not null && IsReadable(configuration.Documents?.PrivateFiles),
        configuration.SshClient is not null && IsReadable(configuration.Documents?.SshClient),
        configuration.AuthorizedKeys is not null && IsReadable(configuration.Documents?.AuthorizedKeys));

    private bool IsReadable(DocumentDeclaration? document) => document is not null && ReadDocuments is not null;

    private IEnumerable<string> WithoutDocument(WorkstationConfiguration configuration)
    {
        var (privateFiles, sshClient, authorizedKeys) = Documented(configuration);
        (bool IsMissing, string Name)[] sections =
        [
            (configuration.PrivateFiles is not null && !privateFiles, DocumentSteps.PrivateFilesName),
            (configuration.SshClient is not null && !sshClient, DocumentSteps.SshClientName),
            (configuration.AuthorizedKeys is not null && !authorizedKeys, DocumentSteps.AuthorizedKeysName),
        ];
        return sections.Where(static section => section.IsMissing).Select(static section => section.Name);
    }
}
