namespace SharedKernel.Inventory.Tool;

/// <summary>One reserved lease, keyed by its hardware address.</summary>
/// <param name="Mac">Uppercase colon-separated hardware address.</param>
/// <param name="Ip">Reserved IPv4 address.</param>
/// <param name="HostName">Optional host name.</param>
/// <param name="Comments">Optional comment.</param>
internal sealed record DhcpReservation(string Mac, string Ip, string? HostName, string? Comments)
{
    /// <summary>Lists the fields that differ from another reservation of the same hardware address.</summary>
    internal List<DhcpDifference> Differences(DhcpReservation live)
    {
        var result = new List<DhcpDifference>();
        Add(result, "ip", live.Ip, Ip);
        Add(result, "hostName", live.HostName ?? "", HostName ?? "");
        Add(result, "comments", live.Comments ?? "", Comments ?? "");
        return result;
    }

    private static void Add(List<DhcpDifference> result, string field, string actual, string expected)
    {
        if (actual != expected)
        {
            result.Add(new(field, actual, expected));
        }
    }
}
