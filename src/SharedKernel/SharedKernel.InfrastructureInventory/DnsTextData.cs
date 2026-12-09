namespace SharedKernel.InfrastructureInventory;

/// <summary>The concatenated character strings of a DNS TXT record.</summary>
/// <param name="Text">The UTF-8 text returned to a DNS client.</param>
public sealed record DnsTextData(string Text) : DnsRecordData("TXT");
