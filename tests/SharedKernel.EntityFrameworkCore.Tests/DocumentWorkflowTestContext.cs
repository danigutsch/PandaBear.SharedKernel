using Microsoft.EntityFrameworkCore;
using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Owns the neutral document workflow schema used by tests.</summary>
/// <param name="options">The test database options.</param>
/// <param name="configurations">The registered workflow and hold model configurations.</param>
internal sealed class DocumentWorkflowTestContext(
    DbContextOptions<DocumentWorkflowTestContext> options,
    IEnumerable<IDbContextConfiguration<DocumentWorkflowTestContext>> configurations) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        foreach (var configuration in configurations)
        {
            configuration.ConfigureModel(modelBuilder);
        }

        modelBuilder.Entity<DocumentLifecycleAuditEntry>(entry =>
        {
            entry.ToTable("lifecycle_audit", "document_workflow_test");
            entry.Property<long>("AuditId");
            entry.HasKey("AuditId");
        });
        modelBuilder.Entity<DocumentShelfMark>(mark =>
        {
            mark.ToTable("shelf_marks", "document_workflow_test");
            mark.HasKey(row => row.RevisionId);
            mark.BelongsToDocumentRevision(row => row.RevisionId).BelongsToDocumentLineage(row => row.LineageId);
        });
    }
}
