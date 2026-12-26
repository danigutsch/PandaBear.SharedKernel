using SharedKernel.ConfigurationFiles;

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

    /// <summary>Reads and validates the configuration under <paramref name="root"/> without following symbolic links.</summary>
    /// <param name="root">The repository root directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The file is missing, larger than 1 MiB, or not a valid configuration of version 1.</exception>
    public static async Task<WorkstationConfiguration> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        var document = await JsonConfigurationFile.Read(
            root, RelativePath, WorkstationJsonContext.Default.WorkstationDocument, cancellationToken).ConfigureAwait(false);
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
        ("ufw", document.Ufw?.Problem),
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
    ];
}
