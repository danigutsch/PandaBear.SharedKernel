using System.Globalization;
using System.Text.Json;
using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Runs a guest as a virtual machine of Incus.</summary>
/// <param name="guest">The guest.</param>
/// <param name="settings">What only Incus needs.</param>
/// <param name="programs">Runs the programs.</param>
/// <param name="runtimeDirectory">The private runtime directory of the account.</param>
internal sealed class IncusGuestProvider(GuestVmDeclaration guest, IncusSettings settings, GuestPrograms programs, string? runtimeDirectory) : IGuestProvider
{
    private const string Pools = "/1.0/storage-pools";
    private const string Networks = "/1.0/networks";
    private const string AccessLists = "/1.0/network-acls";
    private const string Instances = "/1.0/instances";
    private const string PersistentSuffix = "-persist";
    private const string AddressKey = IncusIsolation.AddressKey;
    private const string ProtectionKey = "security.protection.delete";
    private const string Device = IncusIsolation.Device;

    private readonly IncusClient _client = new(programs);
    private readonly IncusIsolation _isolation = new(guest.Network.Bridge, settings.Acl, settings.Pool, guest.Name + PersistentSuffix, guest.Storage.PersistentMount);

    /// <inheritdoc />
    public string Title => "Incus";

    /// <inheritdoc />
    public IReadOnlyList<string> Programs => [IncusClient.Program, "/usr/sbin/zpool"];

    /// <inheritdoc />
    public string Unit => "incus.service";

    /// <inheritdoc />
    public string DeleteAdvice =>
        $"Run 'sudo incus config set {guest.Name} {ProtectionKey}=false' and 'sudo incus delete --force {guest.Name}', which keep the persistent volume.";

    /// <inheritdoc />
    public string? ImageNote => settings.Fingerprint is null
        ? $"guestVm.incus.fingerprint is not declared, so the server of {settings.Image} decides which image the guest gets. Declare the SHA-256 of an image to pin it."
        : null;

    private string PersistentVolume => guest.Name + PersistentSuffix;

    /// <inheritdoc />
    public async Task<bool> HasStorage(CancellationToken cancellationToken) =>
        await _client.Lists(Pools, settings.Pool, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task CreateStorage(string device, CancellationToken cancellationToken) =>
        await _client.Run("The creation of the storage pool", ["storage", "create", settings.Pool, "zfs", "source=" + device], cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<bool> HasPersistentVolume(CancellationToken cancellationToken) =>
        await _client.Lists($"{Pools}/{settings.Pool}/volumes/custom", PersistentVolume, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task CreatePersistentVolume(CancellationToken cancellationToken) =>
        await _client.Run("The creation of the persistent volume", ["storage", "volume", "create", settings.Pool, PersistentVolume], cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<string?> BridgeAddress(CancellationToken cancellationToken) =>
        await _client.Lists(Networks, guest.Network.Bridge, cancellationToken).ConfigureAwait(false)
            ? await _client.Query($"{Networks}/{guest.Network.Bridge}", static network => IncusIsolation.Text(network.GetProperty("config"), AddressKey), cancellationToken).ConfigureAwait(false)
            : null;

    /// <inheritdoc />
    public async Task<string?> BridgeProblem(CancellationToken cancellationToken) =>
        await _client.Query($"{Networks}/{guest.Network.Bridge}", network => _isolation.BridgeProblem(network.GetProperty("config")), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Names a route that contains every range that Incus chooses from, <c>10.x.y.0/24</c>. Incus takes a range inside any route as used, except for
    /// a route whose network is <c>0.0.0.0</c>, and reads only the main table.
    /// </summary>
    public string? RangeProblem(HostRoutes routes) => routes.Routes
        .Where(static route => route.IsInMainTable && route.Range is { Prefix: > 0 and <= 8, Address: not 0 } && route.Range.Overlaps(new Ipv4Range(10u << 24, 8)))
        .Select(route => NoRange($"the route {route.Destination} on {route.Device}"))
        .FirstOrDefault();

    /// <inheritdoc />
    public async Task CreateBridge(CancellationToken cancellationToken)
    {
        string[] command =
        [
            "network", "create", guest.Network.Bridge, $"{AddressKey}={guest.Network.Address ?? "auto"}",
            .. IncusIsolation.BridgeSettings,
        ];
        try
        {
            await _client.Run("The creation of the bridge", command, cancellationToken).ConfigureAwait(false);
        }
        catch (GuestProgramException exception) when (exception.StandardError.Contains("Failed to automatically find an unused IPv4 subnet", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(NoRange("a route that Incus reads"), exception);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PlannedChange>> PlanRules(GuestNetwork network, CancellationToken cancellationToken)
    {
        IncusAccessList rules = new(network.HostAddress, guest.Proxy.Port, guest.Guest.SshPort);
        var path = $"{AccessLists}/{settings.Acl}";
        var exists = await _client.Lists(AccessLists, settings.Acl, cancellationToken).ConfigureAwait(false);
        var (body, removed) = exists
            ? await _client.Query(path, rules.Compare, cancellationToken).ConfigureAwait(false)
            : (rules.NewBody(), []);
        List<PlannedChange> changes = [];
        if (!exists)
        {
            changes.Add(StepGuard.Change($"create the network ACL {settings.Acl}", ChangePrivilege.Elevated, async token =>
                await _client.Run("The creation of the network ACL", ["network", "acl", "create", settings.Acl], token).ConfigureAwait(false)));
        }

        if (body is not null)
        {
            var stale = removed.Count == 0 ? string.Empty : $", and remove {string.Join("; ", removed)}";
            var description = string.Create(
                CultureInfo.InvariantCulture,
                $"let the network ACL {settings.Acl} allow only the proxy at {network.HostAddress}:{guest.Proxy.Port} out and SSH from {network.HostAddress} in{stale}");
            changes.Add(StepGuard.Change(description, ChangePrivilege.Elevated, async token =>
                await _client.Run("The change of the network ACL", ["query", "--request", "PUT", "--data", body, path], token).ConfigureAwait(false)));
        }

        return changes;
    }

    /// <inheritdoc />
    public async Task<GuestMachine> Machine(CancellationToken cancellationToken) =>
        await _client.Lists(Instances, guest.Name, cancellationToken).ConfigureAwait(false)
            ? await _client.Query($"{Instances}/{guest.Name}", Read, cancellationToken).ConfigureAwait(false)
            : new GuestMachine(GuestState.Missing, string.Empty);

    /// <inheritdoc />
    public async Task Create(GuestNetwork network, string cloudInit, CancellationToken cancellationToken)
    {
        await Step(["init", settings.PinnedImage, guest.Name, "--vm", "--no-profiles", "--storage", settings.Pool]).ConfigureAwait(false);
        await RequireImage(cancellationToken).ConfigureAwait(false);
        await Step(["config", "device", "set", guest.Name, "root", "size=" + guest.Storage.RootSize]).ConfigureAwait(false);
        await Step(
        [
            "config", "set", guest.Name, string.Create(CultureInfo.InvariantCulture, $"limits.cpu={guest.Cpus}"), "limits.memory=" + guest.Memory,
            "security.secureboot=true", "security.guestapi=false",
        ]).ConfigureAwait(false);
        await _client.SetCloudInit(guest.Name, cloudInit, runtimeDirectory, cancellationToken).ConfigureAwait(false);

        // WHY: Without the interface for guests, cloud-init can read its data only from a disk.
        await Step(["config", "device", "add", guest.Name, "cloud-init", "disk", "source=cloud-init:config"]).ConfigureAwait(false);
        await Step(
        [
            "config", "device", "add", guest.Name, Device, "nic", .. _isolation.DeviceSettings(network.GuestAddress),
        ]).ConfigureAwait(false);
        await Step(["config", "device", "add", guest.Name, "persist", "disk", "pool=" + settings.Pool, "source=" + PersistentVolume, "path=" + guest.Storage.PersistentMount])
            .ConfigureAwait(false);
        await Step(["start", guest.Name]).ConfigureAwait(false);

        // WHY: The protection comes last, so a guest without it is one whose creation stopped part way.
        await Step(["config", "set", guest.Name, ProtectionKey + "=true"]).ConfigureAwait(false);

        async Task Step(string[] command) => await _client.Run($"incus {command[0]}", command, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task Start(CancellationToken cancellationToken) =>
        await _client.Run("incus start", ["start", guest.Name], cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public string[] InGuest(params string[] command) => [IncusClient.Program, "exec", guest.Name, "--", .. command];

    private GuestMachine Read(JsonElement instance)
    {
        var state = instance.GetProperty("status").GetString() switch
        {
            _ when IncusIsolation.Text(instance.GetProperty("config"), ProtectionKey) != "true" => GuestState.Incomplete,
            "Running" or "Ready" => GuestState.Running,
            _ => GuestState.Stopped,
        };
        var address = instance.GetProperty("devices").TryGetProperty(Device, out var device) ? IncusIsolation.Text(device, AddressKey) : string.Empty;
        return new GuestMachine(state, address, _isolation.GuestProblem(instance));
    }

    private string NoRange(string cause) =>
        $"Incus cannot choose a range for the bridge {guest.Network.Bridge}, because {cause} contains every range that it chooses from (10.x.y.0/24). Take that route down for this run, or declare guestVm.network.address.";

    /// <summary>Checks which image Incus has used, before anything of it runs.</summary>
    private async Task RequireImage(CancellationToken cancellationToken)
    {
        if (settings.Fingerprint is null)
        {
            return;
        }

        var used = await _client.Query($"{Instances}/{guest.Name}", static instance => IncusIsolation.Text(instance.GetProperty("config"), "volatile.base_image"), cancellationToken)
            .ConfigureAwait(false);
        if (used != settings.Fingerprint)
        {
            throw new InvalidOperationException($"The image has the fingerprint {UntrustedText.Shown(used)} and not the declared one, so the guest was not started.");
        }
    }
}
