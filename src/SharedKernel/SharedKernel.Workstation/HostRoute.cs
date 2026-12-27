namespace SharedKernel.Workstation;

/// <summary>A route of the host.</summary>
/// <param name="Destination">The destination, as the host prints it.</param>
/// <param name="Device">The interface, in a form that is safe to print.</param>
/// <param name="Range">The destination as a range.</param>
/// <param name="Table">The routing table, in a form that is safe to print.</param>
/// <param name="IsOwnAddress">Whether it stands for an address of the interface itself or for its broadcast address.</param>
internal sealed record HostRoute(string Destination, string Device, Ipv4Range Range, string Table = HostRoute.MainTable, bool IsOwnAddress = false)
{
    /// <summary>The table that holds the usual routes.</summary>
    public const string MainTable = "main";

    /// <summary>Gets whether the route is in the table that holds the usual routes.</summary>
    public bool IsInMainTable => Table == MainTable;
}
