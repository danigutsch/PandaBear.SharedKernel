using System.Globalization;
using System.Xml.Linq;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Runs a disposable send-only peer whose single configured destination is the receiver's published UDP socket.</summary>
internal static class SyncthingQuicSender
{
    /// <summary>Starts a peer in the engine's host network so the native client must use the published host port.</summary>
    internal static async Task Start(SyncthingRuntime runtime, SyntheticSyncIdentity sender, string receiver, int port, CancellationToken token)
    {
        var target = "quic://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
        var folder = new XElement("folder", new XAttribute("id", "collected"), new XAttribute("path", "/tmp/send"), new XAttribute("type", "sendonly"),
            new XElement("device", new XAttribute("id", sender.DeviceId)), new XElement("device", new XAttribute("id", receiver)));
        var xml = new XElement("configuration", new XAttribute("version", 52), folder,
            new XElement("device", new XAttribute("id", sender.DeviceId)),
            new XElement("device", new XAttribute("id", receiver), new XElement("address", target)),
            new XElement("gui", new XAttribute("enabled", "false")),
            new XElement("options", new XElement("listenAddress", "quic://127.0.0.1:0"),
                new XElement("globalAnnounceEnabled", false), new XElement("localAnnounceEnabled", false),
                new XElement("relaysEnabled", false), new XElement("natEnabled", false), new XElement("urAccepted", -1)));
        var environment = new Dictionary<string, string>(sender.Parameters("PROBE")) { ["PROBE_XML"] = xml.ToString() };
        const string start = """
            umask 077
            unset STHOMEDIR STGUIADDRESS
            mkdir -p /tmp/send/.stfolder /tmp/peer
            printf 'sent only over the published QUIC endpoint' > /tmp/send/quic-transfer
            printf '%s' "$PROBE_CERT" | base64 -d > /tmp/peer/cert.pem
            printf '%s' "$PROBE_KEY" | base64 -d > /tmp/peer/key.pem
            printf '%s' "$PROBE_XML" > /tmp/peer/config.xml
            unset PROBE_CERT PROBE_KEY PROBE_XML
            exec syncthing serve --home=/tmp/peer --no-restart --no-browser --no-upgrade --no-port-probing
            """;
        await runtime.StartAuxiliary(["--network=host", "--user", "1000:1000", "--env", "PROBE_CERT", "--env", "PROBE_KEY", "--env", "PROBE_XML",
            "--entrypoint", "/bin/sh", SyncthingComposeProfile.Image, "-eu", "-c", start], environment, token);
    }
}
