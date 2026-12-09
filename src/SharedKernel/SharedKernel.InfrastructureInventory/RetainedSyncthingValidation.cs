using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates custody, endpoints and paths of an existing native peer.</summary>
internal static class RetainedSyncthingValidation
{
    /// <summary>Checks the peer and both independently owned roots before publishing.</summary>
    internal static void Validate(RetainedSyncthingService service, Inventory inventory, InventoryHost? host,
        HashSet<(string Host, int Port)> listeners, string field, ValidationErrors errors)
    {
        ServiceValidation.ValidateListener(service.Gui.Network, service.Gui.Port, host, listeners, field + ".gui.network", field + ".gui.port", errors);
        ServiceValidation.ValidateListener(service.SyncNetwork, service.SyncPort, host, listeners, field + ".syncNetwork", field + ".syncPort", errors);
        if (!SyncthingDeviceId.IsValid(service.DeviceId) || !RepositoryPath.TryParse(service.ConfigPath, out _)
            || service.ConfigSha256.Length != 64 || !service.ConfigSha256.All(char.IsAsciiHexDigit))
        {
            errors.Add(field + ".reviewedConfig", "Supply the native device identity and a site-relative reviewed configuration with its SHA-256 digest.");
        }

        if (service.GuiUser.Length is 0 or > 128 || service.GuiUser.Any(char.IsControl))
        {
            errors.Add(field + ".guiUser", "Supply the existing GUI username.");
        }

        if (!ValidContentRoots(service, inventory.Services))
        {
            errors.Add(field + ".contentRoot", "Supply disjoint native and content roots and a dedicated container content directory.");
        }

        var peers = service.Folders.SelectMany(folder => folder.Devices).ToHashSet(StringComparer.Ordinal);
        if (peers.Contains(service.DeviceId) || peers.Any(id => !SyncthingDeviceId.IsValid(id)))
        {
            errors.Add(field + ".folders", "Declare canonical remote device identities.");
        }

        SyncthingValidation.ValidateSyncFolders(service.Folders, peers, field, errors);
    }

    private static bool ValidContentRoots(RetainedSyncthingService service, IReadOnlyList<InventoryService> services)
    {
        var target = service.ContentTarget;
        if (!ServiceValidation.AbsoluteDirectory(service.ContentRoot) || !ServiceValidation.AbsoluteDirectory(target) || target.Split('/')[1] is
            "bin" or "boot" or "dev" or "etc" or "home" or "lib" or "lib64" or "opt" or "proc" or "root" or "run" or "sbin" or "sys" or "tmp" or "usr" or "var")
        {
            return false;
        }

        return !services.Where(other => other.Host == service.Host).Any(other => ServiceValidation.Overlaps(service.ContentRoot, other.StorageRoot)
            || other is PaperlessService documents && ServiceValidation.Overlaps(service.ContentRoot, documents.Library.Root)
            || other is RetainedSyncthingService peer && !ReferenceEquals(service, peer) && ServiceValidation.Overlaps(service.ContentRoot, peer.ContentRoot));
    }
}
