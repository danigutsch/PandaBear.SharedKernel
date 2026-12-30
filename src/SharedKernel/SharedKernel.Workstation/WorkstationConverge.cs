using SharedKernel.Convergence;
using SharedKernel.IO;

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
    private const string LinuxOrMacOS = "Linux or macOS";

    private readonly string _root;
    private readonly WorkstationHost _host;

    /// <summary>Creates a run.</summary>
    /// <param name="root">
    /// The absolute root of the repository, with the links in its own path resolved by the caller, for example with <see cref="FilePaths.ResolveLinks"/>, so
    /// that the caller and the run read the same files. A run refuses another path.
    /// </param>
    /// <param name="host">The host.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public WorkstationConverge(string root, WorkstationHost host)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(host);
        _root = root;
        _host = host;
    }

    /// <summary>
    /// Gets the absolute directory of the sources of <c>homeFiles</c>, or <see langword="null"/> for the root. Every other section takes its sources
    /// from the root. Nothing checks who can change the directory. The links in its path are resolved, so that only links below it are refused.
    /// </summary>
    public string? Assets { get; init; }

    /// <summary>Gets whether the sections that change the system may use <c>sudo</c>. On Windows only an elevated process can make the changes that need it.</summary>
    public bool AllowElevation { get; init; }

    /// <summary>Gets the WSL distribution that <c>hyperVFirewall</c> and <c>wslBoot</c> are for. Without it these sections are blocked.</summary>
    public string? Distribution { get; init; }

    /// <summary>
    /// Gets the name of the device that <c>authorizedKeys</c> is for. The run needs it when that section has a document, and refuses the document
    /// of another device.
    /// </summary>
    public string? Device { get; init; }

    /// <summary>
    /// Gets what reads the declared documents of the sections that take part, or <see langword="null"/> when nobody can decrypt; those sections
    /// do not run then. It gets the declaration and whether the run is an apply, and runs once, before the first observation, so that a document
    /// that cannot be read or decrypted leaves the host as it is. For an apply, <c>sudo</c> forgets its credentials first. For a plan it decrypts
    /// no file and returns those documents without content; a plan compares each document that has content, such as a vault item. The run disposes the result as soon as the steps are created, before the first observation.
    /// It is not called in a process with administrator rights, where those sections are blocked.
    /// </summary>
    public Func<DocumentsDeclaration, bool, CancellationToken, Task<ConvergeDocuments>>? ReadDocuments { get; init; }

    /// <summary>
    /// Gets the steps of the caller that install programs. They run in this order after the home directory and the settings of WSL and before
    /// the sections that change the system, and <c>sudo</c> has no credentials when one is observed. <see langword="null"/> as the requirements
    /// of such a step means that it needs none. The sections of root after them, <c>dconf</c>, and <c>userUnits</c> need the last one.
    /// An apply assumes that such a step, or a program that it starts, elevates by itself.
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
    /// The path of the root leads through a link, or the configuration is missing or invalid, or another account can change it, or a document is missing, not valid, or for another device, and
    /// nothing ran but <c>sudo -k</c>. Or the run ended with an exception, and
    /// <c>sudo</c> may still have cached credentials.
    /// </exception>
    /// <exception cref="IOException">The configuration or a directory of it is a link or cannot be read. Nothing ran.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system cannot check who can change the configuration.</exception>
    public async Task<WorkstationConvergeReport> Run(bool apply, CancellationToken cancellationToken)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_root));
        if (Path.TrimEndingDirectorySeparator(FilePaths.ResolveLinks(root)) != root)
        {
            // WHY: When each reader resolves the links itself, a link that changes between two reads mixes the files of two repositories.
            throw new InvalidOperationException("The path of the root leads through a symbolic link. Resolve it once, and pass the result to every read.");
        }

        var configuration = await WorkstationConfiguration.ReadTrusted(root, cancellationToken).ConfigureAwait(false);
        var isWsl = _host.IsLinux && await WslHost.IsWsl(_host.SystemRoot, cancellationToken).ConfigureAwait(false);

        SudoCredentials credentials = new(_host, apply);
        WorkstationSteps steps = new(configuration, root, _host, apply, AllowElevation ? credentials.Runner : null);
        HomeFilesStep? homeFiles = null;
        LanRouteStep? lanRoute = null;
        using var documents = await DocumentSteps.Read(this, configuration, _host, apply, credentials, cancellationToken).ConfigureAwait(false);
        ConvergeSection[] declared = [.. Sections(configuration, steps, documents, () => homeFiles = steps.HomeFiles(Assets), () => lanRoute = steps.LanRoute(), credentials)];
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
            if (await End(credentials).ConfigureAwait(false) is { } remaining)
            {
                throw new InvalidOperationException(remaining, exception);
            }

            throw;
        }

        var failure = await End(credentials).ConfigureAwait(false);
        string[] notes =
        [
            .. (homeFiles?.Notes ?? []).Select(note => $"{homeFiles!.Name}: note: {note}"),
            .. (lanRoute?.Notes ?? []).Select(note => $"{lanRoute!.Name}: note: {note}"),
            .. declared.Where(section => !IsForHost(section)).Select(static section => NotRun(section.Name, section.Platform!)),
            .. WithoutDocument(configuration).Select(static name => NotRun(name, "a decrypted document")),
            .. credentials.Elsewhere is { } sudo ? [$"sudo: note: {sudo} is not {SudoReset.Sudo}, so converge does not make it forget its credentials. Run sudo -k yourself before converge."] : Array.Empty<string>(),
            .. configuration.GuestVm is null ? [] : (string[])[NotRun("guest-vm", "its own command, workstation guest-vm apply")],
            .. configuration.Remote is null ? [] : (string[])[NotRun("remote", "its own command, workstation remote, on another computer")],
        ];
        return new WorkstationConvergeReport(report, verification, notes, failure, apply ? [] : documents.NotCompared(report));

        bool IsForHost(ConvergeSection section) => section.Platform switch
        {
            Linux => _host.IsLinux,
            Wsl => isWsl,
            Windows => _host.IsWindows,
            LinuxOrMacOS => !_host.IsWindows,
            _ => true,
        };
    }

    /// <summary>Makes <c>sudo</c> forget its credentials at the end of a run, or returns why they can still be cached.</summary>
    private async Task<string?> End(SudoCredentials credentials)
    {
        if (PackageSteps.Count > 0)
        {
            credentials.ExpectOthers();
        }

        // WHY: The canceled token of an interrupted run would leave the credentials in place.
        return await credentials.Forget(CancellationToken.None).ConfigureAwait(false);
    }

    private static string NotRun(string name, string need) => $"{name}: not run by converge, because it needs {need}";

    /// <summary>Returns the declared sections in the order in which they run.</summary>
    private IEnumerable<ConvergeSection> Sections(
        WorkstationConfiguration configuration, WorkstationSteps steps, DocumentSteps documents, Func<IConvergenceStep> homeFiles, Func<IConvergenceStep> lanRoute, SudoCredentials credentials)
    {
        var (privateFiles, sshClient, authorizedKeys, gitCredentials) = Documented(configuration);
        string[] programs = PackageSteps is [.., var last] ? [last.Name] : [];
        (bool IsDeclared, ConvergeSection Section)[] sections =
        [
            (privateFiles, OfAccount(DocumentSteps.PrivateFilesName, () => documents.PrivateFiles!, null)),
            (sshClient, OfAccount(DocumentSteps.SshClientName, () => documents.SshClient!, LinuxOrMacOS)),
            (authorizedKeys, OfAccount(DocumentSteps.AuthorizedKeysName, () => documents.AuthorizedKeys!, Linux)),
            (configuration.HomeFiles is not null, OfAccount("home-files", homeFiles, null)),

            // WHY: home-files can install the credential helper that keeps what this step gives to Git.
            (gitCredentials, OfAccount(DocumentSteps.GitCredentialsName, () => documents.GitCredentials!, Linux, "home-files")),
            (configuration.Wsl is { Conf.Count: > 0 }, OfRoot("wsl-conf", steps.WslConf, Wsl)),
            (configuration.Wsl is { Journal.Count: > 0 }, OfRoot("wsl-journal", steps.WslJournal, Wsl)),
            .. PackageSteps.Select(step => (true, OfPackages(step))),
            (configuration.Account is not null, OfRoot("account", steps.Account, Linux, programs)),
            (configuration.SystemFiles is not null, OfRoot("system-files", steps.SystemFiles, Linux, programs)),
            (configuration.SystemdDropIns is not null, OfRoot("systemd-dropins", steps.SystemdDropIns, Linux, programs)),
            (configuration.MarkerFiles is not null, OfRoot("marker-files", steps.MarkerFiles, Linux, programs)),
            (configuration.CpuPackages is not null, OfRoot("cpu-packages", steps.CpuPackages, Linux, programs)),
            (configuration.Ufw is not null, OfRoot("ufw", steps.Ufw, Linux, programs)),

            // WHY: private-files can deliver the prefix that this step reads.
            (configuration.LanRoute is not null, OfRoot("lan-route", lanRoute, Linux, [DocumentSteps.PrivateFilesName, .. programs])),
            (configuration.SshListener is not null, OfRoot("ssh-listener", steps.SshListener, Linux, ["wsl-conf", .. programs])),
            (configuration.LibvirtNetworks is not null, OfRoot("libvirt-network", steps.LibvirtNetworks, Linux, programs)),
            (configuration.Dconf is not null, OfAccount("dconf", steps.Dconf, Linux, programs)),
            (configuration.UserUnits is not null, OfAccount("units", steps.UserUnits, Linux, ["home-files", .. programs])),
            (configuration.Engine?.Server is not null, OfAccount("engine-server", steps.EngineServer, Linux)),
            (configuration.Engine?.Pipe is not null, OfAccount("engine-pipe", steps.EnginePipe, Windows)),

            // WHY: engine-pipe creates the key and pins the server that this step needs.
            (configuration.Engine?.Client is not null, OfAccount("engine-client", steps.EngineClient, null, "engine-pipe")),

            // WHY: home-files can link the Compose plugin that this step checks, and the packages can install the Docker CLI.
            (configuration.Engine?.Local is not null, OfAccount("engine-local", steps.EngineLocal, LinuxOrMacOS, ["home-files", .. programs])),
            (configuration.AcPower is not null, OfWindows("power", steps.AcPower)),
            (configuration.HyperVFirewall is not null, OfWindows("hyperv-firewall", () => steps.HyperVFirewall(RequireDistribution()))),
            (configuration.LoopbackOrder is not null, OfWindows("loopback-order", steps.LoopbackOrder)),
            (configuration.DynamicPorts is not null, OfWindows("dynamic-ports", steps.DynamicPorts)),
            (configuration.Tailscale is not null, OfWindows("tailscale", steps.Tailscale)),
            (configuration.Fonts is not null, OfAccount("fonts", steps.Fonts, Windows, programs)),
            (configuration.WslBoot is not null, OfWindows("wsl-boot", () => steps.WslBoot(RequireDistribution()))),
        ];
        return sections.Where(static entry => entry.IsDeclared).Select(static entry => entry.Section);

        ConvergeSection OfRoot(string name, Func<IConvergenceStep> create, string platform, params string[] requires) =>
            new(name, create) { Platform = platform, MayElevate = AllowElevation, Requires = requires };

        ConvergeSection OfWindows(string name, Func<IConvergenceStep> create) => new(name, create) { Platform = Windows, MayElevate = _host.IsElevated };

        // WHY: The steps start programs of the account, which can start sudo themselves, as Homebrew does.
        ConvergeSection OfPackages(IConvergenceStep step) => new(step.Name, () => step)
        {
            Requires = step.Requires ?? [],
            MayElevate = AllowElevation,
            Prepare = async cancellationToken =>
            {
                // WHY: The first call covers credentials from before this run, the second one those that the step leaves behind.
                credentials.ExpectOthers();
                await credentials.Require(cancellationToken).ConfigureAwait(false);
                credentials.ExpectOthers();
            },
        };

        ConvergeSection OfAccount(string name, Func<IConvergenceStep> create, string? platform, params string[] requires) => new(name, create)
        {
            Platform = platform,
            Requires = requires,
            Prepare = credentials.Require,
        };
    }

    private string RequireDistribution() => Distribution ?? throw new InvalidOperationException("This section is for one WSL distribution. Name it with --distribution.");

    /// <summary>Returns which sections are declared together with their document and can be read.</summary>
    private (bool PrivateFiles, bool SshClient, bool AuthorizedKeys, bool GitCredentials) Documented(WorkstationConfiguration configuration) => (
        configuration.PrivateFiles is not null && IsReadable(configuration.Documents?.PrivateFiles),
        configuration.SshClient is not null && IsReadable(configuration.Documents?.SshClient),
        configuration.AuthorizedKeys is not null && IsReadable(configuration.Documents?.AuthorizedKeys),
        configuration.GitCredentials is not null && IsReadable(configuration.Documents?.GitCredentials));

    private bool IsReadable(DocumentDeclaration? document) => document is not null && ReadDocuments is not null;

    private IEnumerable<string> WithoutDocument(WorkstationConfiguration configuration)
    {
        var (privateFiles, sshClient, authorizedKeys, gitCredentials) = Documented(configuration);
        (bool IsMissing, string Name)[] sections =
        [
            (configuration.PrivateFiles is not null && !privateFiles, DocumentSteps.PrivateFilesName),
            (configuration.GitCredentials is not null && !gitCredentials, DocumentSteps.GitCredentialsName),
            (configuration.SshClient is not null && !sshClient, DocumentSteps.SshClientName),
            (configuration.AuthorizedKeys is not null && !authorizedKeys, DocumentSteps.AuthorizedKeysName),
        ];
        return sections.Where(static section => section.IsMissing).Select(static section => section.Name);
    }
}
