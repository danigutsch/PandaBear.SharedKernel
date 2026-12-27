using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The files of the proxy of a guest: a configuration of squid that allows only tunnels to the names of the allowed domains, and the unit that runs it.</summary>
/// <param name="name">The name of the guest.</param>
internal sealed class GuestProxyFiles(string name)
{
    /// <summary>The program of the proxy.</summary>
    public const string Program = "/usr/sbin/squid";

    /// <summary>The longest service name that squid accepts.</summary>
    private const int MaxServiceName = 32;

    // WHY: The prefix keeps every name apart from the files and the unit of the default squid service.
    private readonly string _id = "guest-" + name;

    /// <summary>Gets the name of the unit.</summary>
    public string Unit => _id + "-proxy.service";

    /// <summary>Gets the path of the unit file.</summary>
    public string UnitPath => "/etc/systemd/system/" + Unit;

    /// <summary>Gets the path of the configuration.</summary>
    public string ConfigurationPath => $"/etc/squid/{_id}.conf";

    /// <summary>Returns the line of the configuration that names the address and the port.</summary>
    /// <param name="network">The addresses.</param>
    /// <param name="port">The port of the proxy.</param>
    public static string Listener(GuestNetwork network, int port) => string.Create(CultureInfo.InvariantCulture, $"http_port {network.HostAddress}:{port}");

    /// <summary>Returns the configuration. The values have closed forms, so none can add a line.</summary>
    /// <param name="network">The addresses.</param>
    /// <param name="port">The port of the proxy.</param>
    /// <param name="domains">The allowed domains.</param>
    public string Configuration(GuestNetwork network, int port, IReadOnlyList<string> domains) => string.Join(
        '\n',
        "# Managed by workstation guest-vm.",
        Listener(network, port),
        $"pid_filename /run/squid/{_id}.pid",
        $"acl guest src {network.GuestAddress}",
        // WHY: Without -n squid asks for the name of an address, and whoever holds the address chooses that name.
        "acl literal dstdom_regex -n ^[0-9.]+$",
        "acl literal dstdom_regex -n :",
        string.Join('\n', Closed(domains).Select(static domain => "acl allowed dstdomain -n " + domain)),
        "acl tls port 443",
        "http_access deny !guest",
        "http_access deny literal",
        "http_access deny !allowed",
        "http_access deny !tls",

        // WHY: The name server decides where an allowed name leads, and squid can reach what the guest must not. squid takes a failed lookup as no
        // match, so the last rule asks for a match to refuse a name without an address.
        $"acl bridge dst {network.Range}",
        "acl local dst 0.0.0.0/32 0.0.0.1-0.255.255.255 10.0.0.0/8 100.64.0.0/10 127.0.0.0/8 169.254.0.0/16 172.16.0.0/12 192.0.0.0/24 192.168.0.0/16 198.18.0.0/15 224.0.0.0/4 240.0.0.0/4",
        "acl local dst ::/128 ::1/128 64:ff9b::/96 64:ff9b:1::/48 2002::/16 fc00::/7 fe80::/10 fec0::/10 ff00::/8",
        "acl resolved dst all",
        "http_access deny bridge",
        "http_access deny local",
        "http_access deny !resolved",
        "http_access allow CONNECT",
        "http_access deny all",
        "cache deny all",
        $"access_log daemon:/var/log/squid/{_id}.log",
        string.Empty);

    /// <summary>Returns the unit.</summary>
    /// <param name="after">The unit that creates the bridge.</param>
    public string UnitContent(string after) =>
        $"""
        # Managed by workstation guest-vm.
        [Unit]
        Description=Allowlist proxy of the guest {name}
        After={after} network-online.target
        Wants=network-online.target

        [Service]
        RuntimeDirectory=squid
        RuntimeDirectoryPreserve=yes
        ExecStartPre=/usr/bin/install -d -o proxy -g proxy /run/squid
        ExecStart={Program} --foreground -f {ConfigurationPath} -n {ServiceName()}
        Restart=on-failure
        RestartSec=5
        NoNewPrivileges=yes
        ProtectSystem=strict
        ReadWritePaths=-/run/squid -/var/log/squid -/var/spool/squid
        ProtectHome=yes
        PrivateTmp=yes

        [Install]
        WantedBy=multi-user.target

        """.ReplaceLineEndings("\n");

    /// <summary>Returns the domains as squid writes them, without those that a declared parent already covers, which squid refuses.</summary>
    private static IEnumerable<string> Closed(IReadOnlyList<string> domains)
    {
        string[] written = [.. domains.Select(static domain => domain.StartsWith("*.", StringComparison.Ordinal) ? domain[1..] : domain).Distinct(StringComparer.Ordinal)];
        return written.Where(domain => !written.Any(parent => parent != domain && parent[0] == '.' && ("." + domain.TrimStart('.')).EndsWith(parent, StringComparison.Ordinal)));
    }

    // WHY: squid accepts only letters and digits in the name of an instance.
    private string ServiceName()
    {
        var plain = "guest" + name.Replace("-", string.Empty, StringComparison.Ordinal);
        return plain[..Math.Min(plain.Length, MaxServiceName)];
    }
}
