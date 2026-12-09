namespace SharedKernel.InfrastructureInventory;

/// <summary>Canonical data of a supported authoritative A, TXT or SRV record.</summary>
/// <param name="Type">The DNS presentation mnemonic.</param>
public abstract record DnsRecordData(string Type);
