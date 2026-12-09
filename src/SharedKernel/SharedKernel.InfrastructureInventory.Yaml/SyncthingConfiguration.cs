using System.Xml.Linq;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Renders the pinned engine's native configuration without including key material.</summary>
public static class SyncthingConfiguration
{
    /// <summary>Renders the private transfer listeners and explicit per-folder trust relationships.</summary>
    /// <param name="service">Validated site peer.</param>
    /// <returns>Native XML for the reviewed Syncthing image.</returns>
    /// <exception cref="ArgumentNullException">The service is null.</exception>
    public static string Render(SyncthingService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        var config = new XElement("configuration", new XAttribute("version", 52),
            service.Folders.OrderBy(folder => folder.Id, StringComparer.Ordinal).Select(folder => Folder(service.Identity.DeviceId, folder)),
            Device(service.Identity.DeviceId),
            service.Peers.OrderBy(peer => peer.DeviceId, StringComparer.Ordinal).Select(peer =>
                new XElement("device", new XAttribute("id", peer.DeviceId), new XElement("address", peer.Address))),
            new XElement("gui", new XAttribute("enabled", true), new XElement("address", "127.0.0.1:8384")),
            new XElement("options",
                new XElement("listenAddress", "tcp://0.0.0.0:22000"),
                new XElement("globalAnnounceEnabled", false), new XElement("localAnnounceEnabled", false),
                new XElement("relaysEnabled", false), new XElement("natEnabled", false),
                new XElement("crashReportingEnabled", false), new XElement("startBrowser", false),
                new XElement("urAccepted", -1), new XElement("autoUpgradeIntervalH", 0)));
        return config.ToString(SaveOptions.DisableFormatting);
    }

    private static XElement Folder(string local, SyncthingFolder folder) =>
        new("folder", new XAttribute("id", folder.Id), new XAttribute("path", "/var/syncthing/files/" + folder.Directory),
            new XAttribute("type", folder.NativeMode), new XAttribute("fsWatcherEnabled", true),
            Device(local), folder.Devices.Order(StringComparer.Ordinal).Select(Device));

    private static XElement Device(string id) => new("device", new XAttribute("id", id));
}
