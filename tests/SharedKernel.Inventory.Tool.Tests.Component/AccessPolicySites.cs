using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Synthetic access policy declarations and observations that pass every check, for a test to change one value of.</summary>
internal static class AccessPolicySites
{
    /// <summary>The pin file of the host-networked app that is pinned by a command flag.</summary>
    internal const string ProbeCompose = """{"services":{"probe":{"command":["--web.listen-address=192.0.2.5:9100","--other=1"]}}}""";

    /// <summary>The pin file of the host-networked app that is pinned by an environment variable.</summary>
    internal const string ResolverCompose = """{"services":{"resolver":{"environment":{"LISTEN_ADDRESS":"192.0.2.5:5380"}}}}""";

    /// <summary>Returns an app access declaration whose apps all pass.</summary>
    internal static JsonObject AppsDeclaration() => JsonNode.Parse("""
        {
          "version": 1,
          "observed": "observed.json",
          "schema": {"addresses": "host_ips", "mode": "bind_mode", "exposed": "exposed", "hostNetwork": "host_network", "path": "path"},
          "serviceTypes": {"browser": "published-or-reason", "direct_protocol": "reason", "metrics_scrape": "none"},
          "references": {"coverage": "rule-10", "tier": "rule-13", "placement": "rule-20"},
          "dataRoot": "/srv/appdata/",
          "tiers": [1, 2, 3],
          "resilienceTier": {"web": 1, "dns": 2, "probe": 3, "resolver": 3, "notes": 1, "moved": 2},
          "placements": {"appliance": "free", "pool_data": "pinned", "movable": "travels", "standby": "moved"},
          "placement": {"web": "movable", "dns": "appliance", "probe": "appliance", "resolver": "appliance", "notes": "pool_data", "moved": "standby"},
          "policy": {
            "web_ui": {"app": "web", "path": ["network", "web_port", "host_ips"], "expect": ["0.0.0.0"], "type": "browser", "publishedAs": "web.example.test", "remoteHumanAccess": "vpn_only", "publicIngress": "disabled"},
            "dns_loop": {"app": "dns", "path": ["ports", 0, "host_ips"], "expect": ["127.0.0.1"], "type": "direct_protocol", "reason": "a resolver answers on its own port", "remoteHumanAccess": "lan", "publicIngress": "disabled"},
            "dns_udp": {"app": "dns", "path": ["ports", 1, "host_ips"], "expect": ["0.0.0.0"], "type": "direct_protocol", "reason": "a resolver answers on its own port", "remoteHumanAccess": "lan", "publicIngress": "disabled"},
            "probe_scrape": {"app": "probe", "type": "metrics_scrape", "remoteHumanAccess": "none", "publicIngress": "disabled", "pinnedBy": {"file": "compose/probe.json", "arg": "--web.listen-address", "expected": "192.0.2.5:9100"}},
            "resolver_admin": {"app": "resolver", "type": "direct_protocol", "reason": "admin console reached by address", "remoteHumanAccess": "lan", "publicIngress": "disabled", "pinnedBy": {"file": "compose/resolver.json", "env": "LISTEN_ADDRESS", "expected": "192.0.2.5:5380"}}
          }
        }
        """)!.AsObject();

    /// <summary>Returns an observation of the apps that passes every check of <see cref="AppsDeclaration"/>.</summary>
    internal static JsonObject AppsObservation() => JsonNode.Parse("""
        {
          "version": 1,
          "apps": [
            {"name": "web", "values": {"network": {"web_port": {"host_ips": ["0.0.0.0"]}, "https_port": {"bind_mode": "exposed", "host_ips": []}}, "storage": {"path": "/srv/appdata/web"}}},
            {"name": "dns", "values": {"ports": [{"host_ips": ["127.0.0.1"]}, {"host_ips": ["0.0.0.0"]}]}},
            {"name": "probe", "values": {"host_network": true}},
            {"name": "resolver", "values": {"host_network": true}},
            {"name": "notes", "values": {"storage": {"path": "/mnt/pool/notes"}}},
            {"name": "moved", "active": false, "values": {}}
          ],
          "standbyStacks": ["moved"],
          "standbyExposed": ["moved"],
          "replicationPrimaries": ["notes"]
        }
        """)!.AsObject();

    /// <summary>Returns a standby access declaration whose entries all pass.</summary>
    internal static JsonObject StandbyDeclaration() => JsonNode.Parse("""
        {
          "version": 1,
          "observed": "observed.json",
          "serviceTypes": {"browser": "published-or-reason", "direct_protocol": "reason", "metrics_scrape": "none"},
          "tlsModes": ["own", "nas_proxy", "none"],
          "bindKeys": {"suffix": "_BIND", "numbered": true},
          "policy": {
            "proxy_https": {"stack": "proxy", "envKey": "PROXY_HTTPS_BIND", "expectBind": "192.0.2.9:443", "type": "browser", "publishedAs": "proxy.example.test", "tls": "own", "remoteHumanAccess": "vpn_only", "publicIngress": "disabled"},
            "proxy_http": {"stack": "proxy", "envKey": "PROXY_HTTP_BIND", "expectBind": ":80", "type": "browser", "reason": "redirect only, served at no name", "tls": "none", "remoteHumanAccess": "vpn_only", "publicIngress": "disabled"},
            "watch": {"stack": "watch", "envKey": "WATCH_BIND2", "expectBind": "192.0.2.9:8080", "type": "metrics_scrape", "tls": "none", "remoteHumanAccess": "none", "publicIngress": "disabled"},
            "node": {"variable": "node_bind", "expectBind": "192.0.2.9:9100", "type": "metrics_scrape", "tls": "none", "remoteHumanAccess": "none", "publicIngress": "disabled"},
            "daemon": {"file": "launchd/daemon.plist", "listenFlag": "--listen", "expectBind": "192.0.2.9:7000", "type": "direct_protocol", "reason": "a daemon protocol", "tls": "none", "remoteHumanAccess": "lan", "publicIngress": "disabled"}
          }
        }
        """)!.AsObject();

    /// <summary>Returns an observation of the standby host that passes every check of <see cref="StandbyDeclaration"/>.</summary>
    internal static JsonObject StandbyObservation() => JsonNode.Parse("""
        {
          "version": 1,
          "stacks": [
            {"name": "proxy", "env": {"PROXY_HTTPS_BIND": "192.0.2.9:443", "PROXY_HTTP_BIND": "0.0.0.0:80", "UNRELATED": "x"}},
            {"name": "watch", "env": {"WATCH_BIND2": "192.0.2.9:8080"}},
            {"name": "bare"}
          ],
          "variables": {"node_bind": "192.0.2.9:9100"}
        }
        """)!.AsObject();

    /// <summary>The LaunchDaemon template of the standby daemon.</summary>
    internal const string DaemonPlist = "<plist><array>\n<string>/bin/daemon</string>\n<string>--listen=192.0.2.9:7000</string>\n</array></plist>\n";
}
