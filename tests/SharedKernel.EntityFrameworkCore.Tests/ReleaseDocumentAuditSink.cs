using SharedKernel.AuditTrail;
using SharedKernel.DocumentWorkflow;
using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Stages lifecycle audit entries in the same PostgreSQL unit of work.</summary>
/// <typeparam name="TContext">The owning context type.</typeparam>
/// <param name="context">The owning context.</param>
/// <param name="failure">The optional test fault raised while appending.</param>
internal sealed class ReleaseDocumentAuditSink<TContext>(TContext context, ReleaseDocumentAuditFailure failure)
    : IAuditTrailSink<DocumentLifecycleAuditEntry>
    where TContext : DbContext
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
