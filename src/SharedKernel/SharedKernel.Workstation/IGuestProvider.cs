using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// What runs a guest: its storage, its bridge, the rules of its network, and the guest itself. Everything else about a guest is the same for every
/// provider and does not know which one it is. A method throws an <see cref="InvalidOperationException"/> when the provider refuses or cannot be asked.
/// </summary>
internal interface IGuestProvider
{
    /// <summary>Gets the name of the provider for a message.</summary>
    string Title { get; }

    /// <summary>Gets the absolute paths of the programs that it needs.</summary>
    IReadOnlyList<string> Programs { get; }

    /// <summary>Gets the unit that creates the bridge when the host starts.</summary>
    string Unit { get; }

    /// <summary>Gets how to delete the guest and keep its persistent volume.</summary>
    string DeleteAdvice { get; }

    /// <summary>Reports whether the storage of the guest exists.</summary>
    Task<bool> HasStorage(CancellationToken cancellationToken);

    /// <summary>Creates the storage on a block device, whose content is lost.</summary>
    Task CreateStorage(string device, CancellationToken cancellationToken);

    /// <summary>Reports whether the volume exists that stays when the guest is created again.</summary>
    Task<bool> HasPersistentVolume(CancellationToken cancellationToken);

    /// <summary>Creates the volume that stays when the guest is created again.</summary>
    Task CreatePersistentVolume(CancellationToken cancellationToken);

    /// <summary>Returns the address of the bridge with its prefix, or <see langword="null"/> when there is no bridge.</summary>
    Task<string?> BridgeAddress(CancellationToken cancellationToken);

    /// <summary>Returns how a present bridge differs from a new one in what isolates the guest, or <see langword="null"/>.</summary>
    Task<string?> BridgeProblem(CancellationToken cancellationToken);

    /// <summary>Returns why the provider cannot choose a range for a new bridge, or <see langword="null"/>.</summary>
    string? RangeProblem(HostRoutes routes);

    /// <summary>Creates the bridge without address translation, routing, IPv6, or a name server, at the declared address or at one that the provider chooses.</summary>
    Task CreateBridge(CancellationToken cancellationToken);

    /// <summary>Returns the changes after which the guest reaches only the proxy, and only the host reaches the SSH server of the guest.</summary>
    Task<IReadOnlyList<PlannedChange>> PlanRules(GuestNetwork network, CancellationToken cancellationToken);

    /// <summary>Gets what the user should know about the image before the guest is created, or <see langword="null"/>.</summary>
    string? ImageNote { get; }

    /// <summary>Returns the guest.</summary>
    Task<GuestMachine> Machine(CancellationToken cancellationToken);

    /// <summary>Creates and starts the guest. Only a guest that started is marked as complete.</summary>
    /// <param name="network">The addresses.</param>
    /// <param name="cloudInit">The cloud-init data.</param>
    /// <param name="cancellationToken">Cancels the work before the next program.</param>
    Task Create(GuestNetwork network, string cloudInit, CancellationToken cancellationToken);

    /// <summary>Starts the guest.</summary>
    Task Start(CancellationToken cancellationToken);

    /// <summary>Returns the command of root that runs a command in the guest without its network.</summary>
    string[] InGuest(params string[] command);
}
