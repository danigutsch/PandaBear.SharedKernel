using System.Globalization;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates Syncthing devices, folders and certificate bindings.</summary>
internal static class SyncthingValidation
{
    /// <summary>Checks this peer against the site's secrets and allocated listeners.</summary>
    internal static void Validate(ISyncthingService placement, InventoryHost? host, Inventory inventory, HashSet<string> ids,
        HashSet<(string Host, int Port)> listeners, string field, ValidationErrors errors)
    {
        if (placement is RetainedSyncthingService retained)
        {
            RetainedSyncthingValidation.Validate(retained, inventory, host, listeners, field, errors);
            return;
        }

        var service = (SyncthingService)placement;
        ServiceValidation.ValidateListener(service.SyncNetwork, service.SyncPort, host, listeners, field + ".syncNetwork", field + ".syncPort", errors);
        var identity = service.Identity;
        if (!SyncthingDeviceId.IsValid(identity.DeviceId))
        {
            errors.Add(field + ".deviceId", "Supply a canonical Syncthing device ID.");
        }

        if (identity.Certificate.Secret == identity.PrivateKey.Secret)
        {
            errors.Add(field + ".identity", "The certificate and private key require different encrypted fields.");
        }

        foreach (var binding in new[] { identity.Certificate, identity.PrivateKey })
        {
            ServiceValidation.ValidateSecret(binding.Secret, inventory.Secrets, field + ".passwordSecret", errors);
            if (!ServiceValidation.Name(binding.Parameter) || !ids.Add(binding.Parameter))
            {
                errors.Add(field + ".identity", "The identity bindings require unique secret parameter names.");
            }
        }

        var peers = new HashSet<string>(StringComparer.Ordinal);
        if (service.Peers.Count == 0 || service.Peers.Any(peer => !peers.Add(peer.DeviceId) || peer.DeviceId == identity.DeviceId
            || !SyncthingDeviceId.IsValid(peer.DeviceId) || !StaticTcpAddress(peer.Address)))
        {
            errors.Add(field + ".peers", "Supply distinct remote device IDs and explicit TCP addresses.");
        }

        ValidateSyncFolders(service.Folders, peers, field, errors);
    }

    /// <summary>Requires globally distinct device identities across all service placements.</summary>
    internal static void ValidateIdentities(IReadOnlyList<InventoryService> services, ValidationErrors errors)
    {
        var devices = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < services.Count; index++)
        {
            if (services[index] is ISyncthingService peer && !devices.Add(peer.DeviceId))
            {
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"services[{index}].deviceId"), "Each running resource requires its own device identity.");
            }
        }
    }

    private static bool StaticTcpAddress(string value) => Uri.TryCreate(value, UriKind.Absolute, out var address)
        && address.IsWellFormedOriginalString() && address.Scheme == "tcp" && address.Port is > 0 and <= 65535
        && address.UserInfo.Length == 0 && address.HostNameType is (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)
        && string.Equals(value, "tcp://" + address.Authority, StringComparison.Ordinal);

    /// <summary>Checks native folder names, directions, directories and shared device membership.</summary>
    internal static void ValidateSyncFolders(IReadOnlyList<SyncthingFolder> folders, HashSet<string> peers, string field, ValidationErrors errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (folders.Count == 0 || folders.Any(folder => !SyncFolderName(folder.Id) || !ids.Add(folder.Id)
            || !SyncFolderName(folder.Directory) || !directories.Add(folder.Directory) || !Enum.IsDefined(folder.Mode) || !ValidMembers(folder.Devices, peers)))
        {
            errors.Add(field + ".folders", "Supply distinct folder IDs and directory names, each with a nonempty selection of unique declared peers.");
        }
    }

    private static bool ValidMembers(IReadOnlyList<string> devices, HashSet<string> peers) => devices.Count > 0
        && devices.All(peers.Contains) && devices.Distinct(StringComparer.Ordinal).Count() == devices.Count;

    private static bool SyncFolderName(string name) => name.Length is > 0 and <= 64 && char.IsAsciiLetterOrDigit(name[0])
        && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-');
}
