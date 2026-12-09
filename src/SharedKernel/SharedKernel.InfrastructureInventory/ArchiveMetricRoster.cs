namespace SharedKernel.InfrastructureInventory;

/// <summary>Reads enabled archives from a site-owned YAML flag or a labeled collection of records.</summary>
/// <param name="File">Site-relative YAML declaration.</param>
/// <param name="Field">Top-level flag or collection field.</param>
/// <param name="Member">Record field that identifies a labeled archive.</param>
/// <param name="Enabled">Record field that enables the archive.</param>
/// <param name="Label">Native metric label identifying the same archive.</param>
public sealed record ArchiveMetricRoster(string File, string Field, string? Member, string? Enabled, string? Label);
