namespace SharedKernel.Workstation;

/// <summary>A route of the host.</summary>
/// <param name="Destination">The destination, as the host prints it.</param>
/// <param name="Device">The interface, in a form that is safe to print.</param>
/// <param name="Range">The destination as a range.</param>
internal sealed record HostRoute(string Destination, string Device, Ipv4Range Range);
