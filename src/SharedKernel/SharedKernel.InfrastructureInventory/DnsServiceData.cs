namespace SharedKernel.InfrastructureInventory;

/// <summary>The service selection fields of an SRV record.</summary>
/// <param name="Priority">The service priority.</param>
/// <param name="Weight">The service weight.</param>
/// <param name="Port">The service port.</param>
/// <param name="Target">The canonical DNS hostname, or the root for an unavailable service.</param>
public sealed record DnsServiceData(ushort Priority, ushort Weight, ushort Port, string Target) : DnsRecordData("SRV");
