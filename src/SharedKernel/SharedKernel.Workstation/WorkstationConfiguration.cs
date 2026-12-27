using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;
using SharedKernel.Packages;

namespace SharedKernel.Workstation;

/// <summary>
/// The consumer policy in <c>.config/sharedkernel-workstation.json</c>: one optional section for each part of a workstation.
/// <see cref="Read"/> validates every section; errors name the file and the JSON path of the problem.
/// </summary>
public sealed class WorkstationConfiguration
{
    /// <summary>The configuration path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-workstation.json";

    private readonly WorkstationDocument _document;

    private WorkstationConfiguration(WorkstationDocument document)
    {
        _document = document;
    }

    /// <summary>Gets the <c>userUnits</c> section, or <see langword="null"/> when the file has none.</summary>
    public UserUnitsDeclaration? UserUnits => _document.UserUnits;

    /// <summary>Gets the <c>acPower</c> section, or <see langword="null"/> when the file has none.</summary>
    public AcPowerDeclaration? AcPower => _document.AcPower;

    /// <summary>Gets the <c>hyperVFirewall</c> section, or <see langword="null"/> when the file has none.</summary>
    public HyperVFirewallDeclaration? HyperVFirewall => _document.HyperVFirewall;

    /// <summary>Gets the <c>ufw</c> section, or <see langword="null"/> when the file has none.</summary>
    public UfwDeclaration? Ufw => _document.Ufw;

    /// <summary>Gets the <c>libvirtNetworks</c> section, or <see langword="null"/> when the file has none.</summary>
    public LibvirtNetworksDeclaration? LibvirtNetworks => _document.LibvirtNetworks;

    /// <summary>Gets the <c>podmanPrune</c> section, or <see langword="null"/> when the file has none.</summary>
    public PodmanPruneDeclaration? PodmanPrune => _document.PodmanPrune;

    /// <summary>Gets the <c>gitHubCliBridge</c> section, or <see langword="null"/> when the file has none.</summary>
    public GitHubCliBridgeDeclaration? GitHubCliBridge => _document.GitHubCliBridge;

    /// <summary>
    /// Gets the <c>homeFiles</c> section, or <see langword="null"/> when the file has none. A kind that this library does not have is
    /// reported by the <see cref="HomeFilesStep"/>, because its host can add kinds.
    /// </summary>
    public HomeFilesDeclaration? HomeFiles => _document.HomeFiles;

    /// <summary>Gets the <c>sshClient</c> section, or <see langword="null"/> when the file has none.</summary>
    public SshClientDeclaration? SshClient => _document.SshClient;

    /// <summary>Gets the <c>authorizedKeys</c> section, or <see langword="null"/> when the file has none.</summary>
    public AuthorizedKeysDeclaration? AuthorizedKeys => _document.AuthorizedKeys;

    /// <summary>Gets the <c>sshListener</c> section, or <see langword="null"/> when the file has none.</summary>
    public SshListenerDeclaration? SshListener => _document.SshListener;

    /// <summary>Gets the <c>engine</c> section, or <see langword="null"/> when the file has none.</summary>
    public EngineDeclaration? Engine => _document.Engine;

    /// <summary>Gets the <c>wsl</c> section, or <see langword="null"/> when the file has none.</summary>
    public WslDeclaration? Wsl => _document.Wsl;

    /// <summary>Gets the <c>systemFiles</c> section, or <see langword="null"/> when the file has none.</summary>
    public SystemFilesDeclaration? SystemFiles => _document.SystemFiles;

    /// <summary>Gets the <c>privateFiles</c> section, or <see langword="null"/> when the file has none.</summary>
    public PrivateFilesDeclaration? PrivateFiles => _document.PrivateFiles;

    /// <summary>Gets the <c>gitCredentials</c> section, or <see langword="null"/> when the file has none.</summary>
    public GitCredentialsDeclaration? GitCredentials => _document.GitCredentials;

    /// <summary>Gets the <c>dconf</c> section, or <see langword="null"/> when the file has none.</summary>
    public DconfDeclaration? Dconf => _document.Dconf;

    /// <summary>Gets the <c>account</c> section, or <see langword="null"/> when the file has none.</summary>
    public AccountDeclaration? Account => _document.Account;

    /// <summary>Gets the <c>systemdDropIns</c> section, or <see langword="null"/> when the file has none.</summary>
    public SystemdDropInsDeclaration? SystemdDropIns => _document.SystemdDropIns;

    /// <summary>Gets the <c>markerFiles</c> section, or <see langword="null"/> when the file has none.</summary>
    public MarkerFilesDeclaration? MarkerFiles => _document.MarkerFiles;

    /// <summary>Gets the <c>cpuPackages</c> section, or <see langword="null"/> when the file has none.</summary>
    public CpuPackagesDeclaration? CpuPackages => _document.CpuPackages;

    /// <summary>Gets the <c>documents</c> section, or <see langword="null"/> when the file has none.</summary>
    public DocumentsDeclaration? Documents => _document.Documents;

    /// <summary>Gets the <c>guestVm</c> section, or <see langword="null"/> when the file has none.</summary>
    internal GuestVmDeclaration? GuestVm => _document.GuestVm;

    /// <summary>
    /// Reads and validates the configuration under <paramref name="root"/> without following symbolic links. It does not check who can change the
    /// file: a declaration for a step that can run through <c>sudo</c> or in an elevated process must come from <see cref="ReadTrusted"/>.
    /// </summary>
    /// <param name="root">The repository root directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The file is missing, larger than 1 MiB, or not a valid configuration of version 1.</exception>
    public static async Task<WorkstationConfiguration> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        return Validated(await JsonConfigurationFile.Read(
            root, RelativePath, WorkstationJsonContext.Default.WorkstationDocument, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Reads and validates the configuration like <see cref="Read"/> for a step that can run with administrator rights, starts a program that the
    /// configuration names, or decides where a secret goes. Only the running account or root may be able to change the file, its directory, and
    /// <paramref name="root"/>, and no other account may be able to exchange a directory above it. On Windows the administrators and the system
    /// count as root, and the directories above the root are not checked. On macOS the directories are checked by path, so an exchange between the
    /// check and the opening of the file is not excluded. The content comes from the same open file that was checked.
    /// </summary>
    /// <param name="root">The absolute repository root directory, with its symbolic links resolved by the caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another account can change the configuration, or the file is missing, larger than 1 MiB, or not a valid configuration of version 1.
    /// </exception>
    /// <exception cref="IOException">The file or a directory is a link or cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system is not Linux, macOS, or Windows.</exception>
    public static async Task<WorkstationConfiguration> ReadTrusted(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        byte[]? content;
        try
        {
            var file = RepositoryPath.Parse(RelativePath);
            const string use = $"{RelativePath} decides which programs run, what an elevated command does, or where a secret goes";
            content = OperatingSystem.IsLinux() ? await TrustedSource.Read(root, file, use, JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false)
                : OperatingSystem.IsMacOS() ? await UnixTrustedFile.Read(root, file, use, JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false)
                : OperatingSystem.IsWindows() ? await WindowsTrustedSource.Read(root, RelativePath, JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false)
                : throw new PlatformNotSupportedException("A trusted configuration needs Linux, macOS, or Windows.");
        }
        catch (IOException exception) when (!File.Exists(Path.Join(root, RelativePath)))
        {
            throw new InvalidOperationException($"{RelativePath} does not exist.", exception);
        }

        return content is null
            ? throw new InvalidOperationException($"{RelativePath} is larger than 1 MiB.")
            : Validated(JsonConfigurationFile.Parse(content, RelativePath, WorkstationJsonContext.Default.WorkstationDocument));
    }

    private static WorkstationConfiguration Validated(WorkstationDocument document)
    {
        if (document.Version != 1)
        {
            throw new InvalidOperationException($"{RelativePath}: $.version must be 1.");
        }

        foreach (var (section, problem) in Problems(document))
        {
            if (problem is not null)
            {
                throw new InvalidOperationException($"{RelativePath}: $.{section}.{problem}");
            }
        }

        return new WorkstationConfiguration(document);
    }

    private static (string Section, string? Problem)[] Problems(WorkstationDocument document) =>
    [
        ("userUnits", document.UserUnits?.Problem),
        ("acPower", document.AcPower?.Problem),
        ("hyperVFirewall", document.HyperVFirewall?.Problem),
        ("ufw", document.Ufw?.Problem ?? document.Ufw?.GuestProblem(document.GuestVm?.Network?.Address)),
        ("libvirtNetworks", document.LibvirtNetworks?.Problem),
        ("podmanPrune", document.PodmanPrune?.Problem),
        ("gitHubCliBridge", document.GitHubCliBridge?.Problem),
        ("homeFiles", document.HomeFiles?.Problem),
        ("sshClient", document.SshClient?.Problem),
        ("authorizedKeys", document.AuthorizedKeys?.Problem),
        ("sshListener", document.SshListener?.Problem),
        ("engine", document.Engine?.Problem),
        ("wsl", document.Wsl?.Problem),
        ("systemFiles", document.SystemFiles?.Problem),
        ("privateFiles", document.PrivateFiles?.Problem),
        ("gitCredentials", document.GitCredentials?.Problem),
        ("dconf", document.Dconf?.Problem),
        ("account", document.Account?.Problem),
        ("systemdDropIns", document.SystemdDropIns?.Problem),
        ("markerFiles", document.MarkerFiles?.Problem),
        ("cpuPackages", document.CpuPackages?.Problem),
        ("documents", document.Documents?.Problem),
        ("guestVm", document.GuestVm?.Problem),
    ];
}
