using System.Globalization;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

internal static partial class ServiceValidation
{
    private static void ValidateSyncthing(SyncthingService service, InventoryHost? host, Inventory inventory, HashSet<string> ids,
        HashSet<(string Host, int Port)> listeners, string field, ValidationErrors errors)
    {
        ValidateListener(service.SyncNetwork, service.SyncPort, host, listeners, field + ".syncNetwork", field + ".syncPort", errors);
        var identity = service.Identity;
        if (!SyncthingDeviceId.IsValid(identity.DeviceId))
        {
            Report(errors, field + ".deviceId", "Supply a canonical Syncthing device ID.");
        }

        if (identity.Certificate.Secret == identity.PrivateKey.Secret)
        {
            Report(errors, field + ".identity", "The certificate and private key require different encrypted fields.");
        }

        foreach (var binding in new[] { identity.Certificate, identity.PrivateKey })
        {
            ValidateSecret(binding.Secret, inventory.Secrets, field + ".passwordSecret", errors);
            if (!Name(binding.Parameter) || !ids.Add(binding.Parameter))
            {
                Report(errors, field + ".identity", "The identity bindings require unique secret parameter names.");
            }
        }

        var peers = new HashSet<string>(StringComparer.Ordinal);
        if (service.Peers.Count == 0 || service.Peers.Any(peer => !peers.Add(peer.DeviceId) || peer.DeviceId == identity.DeviceId
            || !SyncthingDeviceId.IsValid(peer.DeviceId) || !StaticTcpAddress(peer.Address)))
        {
            Report(errors, field + ".peers", "Supply distinct remote device IDs and explicit TCP addresses.");
        }

        ValidateSyncFolders(service.Folders, peers, field, errors);
    }

    private static void ValidateSyncthingIdentities(IReadOnlyList<InventoryService> services, ValidationErrors errors)
    {
        var devices = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < services.Count; index++)
        {
            if (services[index] is SyncthingService sync && !devices.Add(sync.Identity.DeviceId))
            {
                Report(errors, string.Create(CultureInfo.InvariantCulture, $"services[{index}].deviceId"), "Each running resource requires its own device identity.");
            }
        }
    }

    private static bool StaticTcpAddress(string value) => Uri.TryCreate(value, UriKind.Absolute, out var address)
        && address.IsWellFormedOriginalString() && address.Scheme == "tcp" && address.Port is > 0 and <= 65535
        && address.UserInfo.Length == 0 && address.HostNameType is (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)
        && string.Equals(value, "tcp://" + address.Authority, StringComparison.Ordinal);

    private static void ValidateSyncFolders(IReadOnlyList<SyncthingFolder> folders, HashSet<string> peers, string field, ValidationErrors errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (folders.Count == 0 || folders.Any(folder => !SyncFolderName(folder.Id) || !ids.Add(folder.Id)
            || !SyncFolderName(folder.Directory) || !directories.Add(folder.Directory) || !ValidMembers(folder.Devices, peers)))
        {
            Report(errors, field + ".folders", "Supply distinct folder IDs and directory names, each with a nonempty selection of unique declared peers.");
        }
    }

    private static bool ValidMembers(IReadOnlyList<string> devices, HashSet<string> peers) => devices.Count > 0
        && devices.All(peers.Contains) && devices.Distinct(StringComparer.Ordinal).Count() == devices.Count;

    private static bool SyncFolderName(string name) => name.Length is > 0 and <= 64 && char.IsAsciiLetterOrDigit(name[0])
        && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-');
}
