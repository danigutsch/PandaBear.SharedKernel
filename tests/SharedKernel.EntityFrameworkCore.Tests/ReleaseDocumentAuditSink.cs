using SharedKernel.AuditTrail;
using SharedKernel.DocumentWorkflow;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Stages lifecycle audit entries in the same PostgreSQL unit of work.</summary>
/// <param name="context">The owning context.</param>
/// <param name="failure">The optional test fault raised while appending.</param>
internal sealed class ReleaseDocumentAuditSink(DocumentWorkflowTestContext context, ReleaseDocumentAuditFailure failure)
    : IAuditTrailSink<DocumentLifecycleAuditEntry>
{
    /// <inheritdoc />
    public ValueTask Append(DocumentLifecycleAuditEntry entry, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        context.Set<DocumentLifecycleAuditEntry>().Add(entry);
        failure.Check();
        return ValueTask.CompletedTask;
    }
}
