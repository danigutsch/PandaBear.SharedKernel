namespace SharedKernel.InfrastructureInventory;

/// <summary>One site-managed DNS record, including non-wire ownership metadata.</summary>
/// <param name="Name">The absolute owner name, without the trailing dot.</param>
/// <param name="Data">The type and canonical record data.</param>
/// <param name="Ttl">The authoritative TTL in seconds.</param>
/// <param name="Disabled">Whether the record must be absent from DNS answers.</param>
/// <param name="Comments">Optional administrative comments.</param>
public sealed record AuthoritativeDnsRecord(string Name, DnsRecordData Data, int Ttl, bool Disabled, string? Comments);
