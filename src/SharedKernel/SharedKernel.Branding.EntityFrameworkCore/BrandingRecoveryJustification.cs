namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>Why a Branding source recovery happened and who performed it.</summary>
/// <param name="Reason">Operator-supplied reason for the recovery.</param>
/// <param name="IncidentReference">Reference to the incident that required the recovery.</param>
/// <param name="Actor">Operator who performed the recovery.</param>
internal sealed record BrandingRecoveryJustification(string Reason, string IncidentReference, string Actor);
