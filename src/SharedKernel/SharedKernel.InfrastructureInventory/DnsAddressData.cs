namespace SharedKernel.InfrastructureInventory;

/// <summary>An IPv4 address in canonical four-octet notation.</summary>
/// <param name="Address">The IPv4 address.</param>
public sealed record DnsAddressData(string Address) : DnsRecordData("A");
