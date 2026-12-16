
namespace SharedKernel.ContentRights;

/// <summary>A content credit with its retained audit history.</summary>
/// <param name="Credit">The recorded credit.</param>
/// <param name="Audit">The audit records, oldest first.</param>
public sealed record ContentCreditReview(ContentCredit Credit, IReadOnlyList<ContentCreditAuditRecord> Audit);
