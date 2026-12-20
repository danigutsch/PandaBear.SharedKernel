namespace SharedKernel.Inventory.Tool;

/// <summary>The fields of one DHCP scope that the declaration owns, either declared or read back from the server.</summary>
internal sealed record DhcpScope
{
    /// <summary>Gets the scope name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the first address of the dynamic pool.</summary>
    public required string Start { get; init; }

    /// <summary>Gets the last address of the dynamic pool.</summary>
    public required string End { get; init; }

    /// <summary>Gets the subnet mask.</summary>
    public required string Mask { get; init; }

    /// <summary>Gets the router address handed to clients.</summary>
    public required string Router { get; init; }

    /// <summary>Gets the domain name handed to clients.</summary>
    public required string Domain { get; init; }

    /// <summary>Gets the resolvers handed to clients, in order.</summary>
    public required IReadOnlyList<string> DnsServers { get; init; }

    /// <summary>Gets whether the server updates DNS for leases.</summary>
    public required bool DnsUpdates { get; init; }

    /// <summary>Gets the lease time in days.</summary>
    public required int LeaseDays { get; init; }

    /// <summary>Gets whether the server advertises the address it detects for itself; a declaration always sets false.</summary>
    public required bool UseThisDnsServer { get; init; }

    /// <summary>Gets whether only reserved clients are served.</summary>
    public required bool OnlyReserved { get; init; }

    /// <summary>Gets the reservations.</summary>
    public required IReadOnlyList<DhcpReservation> Reservations { get; init; }

    /// <summary>Lists the owned fields as name and value text, in a stable order.</summary>
    public IReadOnlyList<(string Field, string Value)> Values() =>
    [
        ("startingAddress", Start), ("endingAddress", End), ("subnetMask", Mask), ("routerAddress", Router), ("domainName", Domain),
        ("dnsUpdates", Text(DnsUpdates)), ("leaseTimeDays", LeaseDays.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("useThisDnsServer", Text(UseThisDnsServer)), ("dnsServers", string.Join(',', DnsServers)), ("allowOnlyReservedLeases", Text(OnlyReserved))
    ];

    private static string Text(bool value) => value ? "true" : "false";
}
