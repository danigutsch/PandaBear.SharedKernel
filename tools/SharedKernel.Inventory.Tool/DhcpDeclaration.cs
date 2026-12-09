using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;
using static SharedKernel.Inventory.Tool.TechnitiumSiteFile;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared DHCP scope and reservations of one site, with the explicit cutover gate.</summary>
/// <param name="Admin">Administration origin and credential reference.</param>
/// <param name="Cutover">Whether this server is declared to be the network's DHCP server; creating the scope is that cutover.</param>
/// <param name="HostNetwork">Declared fact: the server shares the host network namespace and so receives client broadcasts.</param>
/// <param name="PublishedUdp67">Declared fact: the server publishes 67/udp to the network.</param>
/// <param name="Scope">The declared scope.</param>
internal sealed record DhcpDeclaration(TechnitiumAdmin Admin, bool Cutover, bool HostNetwork, bool PublishedUdp67, DhcpScope Scope)
{
    /// <summary>Gets whether a client broadcast can reach the server at all.</summary>
    internal bool Reachable => HostNetwork || PublishedUdp67;

    /// <summary>Reads and validates the whole declaration before any credential is resolved.</summary>
    /// <exception cref="FormatException">A field is missing, unknown, duplicated or malformed, or a reservation is unsafe.</exception>
    internal static async Task<DhcpDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await TechnitiumSiteFile.Read(path, ct, "version", "endpoint", "admin", "cutover", "listener", "scope").ConfigureAwait(false);
        var listener = Fields(root["listener"], "hostNetwork", "publishedUdp67");
        return new(TechnitiumAdmin.Read(root["endpoint"], root["admin"]), Flag(root["cutover"]), Flag(listener["hostNetwork"]), Flag(listener["publishedUdp67"]), ReadScope(root["scope"]));
    }

    private static DhcpScope ReadScope(YamlValue node)
    {
        var fields = Fields(node, ["name", "startingAddress", "endingAddress", "subnetMask", "routerAddress", "domainName", "dnsServers"],
            ["dnsUpdates", "leaseTimeDays", "allowOnlyReservedLeases", "reservations"]);
        var start = DhcpAddress.Ip(Text(fields["startingAddress"]));
        var end = DhcpAddress.Ip(Text(fields["endingAddress"]));
        var servers = Strings(fields["dnsServers"]).Select(DhcpAddress.Ip).ToList();
        var days = fields.TryGetValue("leaseTimeDays", out var lease) ? Count(lease, 365) : 1;
        if (servers.Count == 0 || servers.Distinct().Count() != servers.Count || DhcpAddress.Number(start) > DhcpAddress.Number(end) || days == 0)
        {
            throw Invalid();
        }

        return new()
        {
            Name = Name(Text(fields["name"])),
            Start = start,
            End = end,
            Mask = DhcpAddress.Ip(Text(fields["subnetMask"])),
            Router = DhcpAddress.Ip(Text(fields["routerAddress"])),
            Domain = Domain(Text(fields["domainName"])),
            DnsServers = servers,
            LeaseDays = days,
            UseThisDnsServer = false,
            DnsUpdates = fields.TryGetValue("dnsUpdates", out var updates) && Flag(updates),
            OnlyReserved = fields.TryGetValue("allowOnlyReservedLeases", out var only) && Flag(only),
            Reservations = ReadReservations(fields.TryGetValue("reservations", out var list) ? list : null, start, end)
        };
    }

    // A reservation inside the pool would be handed out dynamically as well, and a randomised hardware address rotates and silently stops matching.
    private static List<DhcpReservation> ReadReservations(YamlValue? node, string start, string end)
    {
        var result = new List<DhcpReservation>();
        foreach (var item in node is null ? [] : Items(node))
        {
            var fields = Fields(item, ["mac", "ip"], ["hostName", "comments"]);
            var mac = DhcpAddress.Mac(Text(fields["mac"]));
            var ip = DhcpAddress.Ip(Text(fields["ip"]));
            if (DhcpAddress.Randomised(mac) || DhcpAddress.InRange(ip, start, end) || result.Count >= 1024 || result.Any(entry => entry.Mac == mac || entry.Ip == ip))
            {
                throw Invalid();
            }

            result.Add(new(mac, ip, Optional(fields, "hostName"), Optional(fields, "comments")));
        }

        return result;
    }

    private static string? Optional(Dictionary<string, YamlValue> fields, string key)
        => fields.TryGetValue(key, out var value) && Text(value) is { Length: <= 255 } text ? text : fields.ContainsKey(key) ? throw Invalid() : null;

    private static string Name(string value)
        => value.Length <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? value : throw Invalid();

    private static string Domain(string value)
        => value.Length <= 253 && value.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '.') && !value.StartsWith('.', StringComparison.Ordinal) && !value.EndsWith('.', StringComparison.Ordinal) ? value : throw Invalid();
}
