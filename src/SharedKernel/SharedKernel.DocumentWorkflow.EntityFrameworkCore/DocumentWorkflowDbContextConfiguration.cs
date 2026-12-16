using Microsoft.EntityFrameworkCore;
using SharedKernel.EntityFrameworkCore;
using static SharedKernel.DocumentWorkflow.EntityFrameworkCore.DocumentWorkflowSchema;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Maps the lineage and revision tables in the owning context.</summary>
/// <typeparam name="TContext">The context that owns the tables.</typeparam>
/// <param name="storage">The validated storage options.</param>
internal sealed class DocumentWorkflowDbContextConfiguration<TContext>(DocumentWorkflowStorageOptions storage) : IDbContextConfiguration<TContext>
    where TContext : DbContext
{
    /// <summary>The rule requiring a unique revision number in each lineage.</summary>
    internal const string RevisionNumberRule = "document-workflow.revision-number";

    /// <summary>The rule allowing each revision to be replaced only once.</summary>
    internal const string ReplacementRule = "document-workflow.replacement";

    private const int TextLength = 256;
    private const int StatusLength = 32;

    /// <inheritdoc />
    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<DocumentLineageRow>(lineage =>
        {
            lineage.ToTable(LineagesTable, Schema);
            lineage.HasKey(row => row.Id);
            lineage.Property(row => row.Id).ValueGeneratedNever();
            lineage.Property(row => row.Version).IsConcurrencyToken();
            lineage.HasMany(row => row.Revisions).WithOne().HasForeignKey(revision => revision.LineageId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DocumentRevisionRow>(revision =>
        {
            revision.ToTable(RevisionsTable, Schema);
            revision.HasKey(row => row.Id);
            revision.Property(row => row.Id).HasColumnName(RevisionIdColumn).ValueGeneratedNever();
            revision.Property(row => row.Status).HasConversion<string>().HasMaxLength(StatusLength);
            revision.Property(row => row.SourceVersion).HasMaxLength(DocumentOrigin.MaximumTextLength);
            revision.Property(row => row.TemplateId).HasMaxLength(DocumentOrigin.MaximumTextLength);
            revision.Property(row => row.TemplateVersion).HasMaxLength(DocumentOrigin.MaximumTextLength);
            revision.Property(row => row.FinalizedAt).HasColumnName(FinalizedAtColumn);
            revision.Property(row => row.RetentionExpiresAt).HasColumnName(RetentionExpiresAtColumn);
            revision.Property(row => row.ArtifactReference).HasMaxLength(DocumentArtifact.MaximumReferenceLength);
            revision.Property(row => row.ArtifactName).HasMaxLength(DocumentArtifact.MaximumNameLength);
            revision.Property(row => row.ArtifactLength).HasColumnName(ArtifactLengthColumn);
            revision.Property(row => row.ArtifactSha256).HasColumnName(ArtifactSha256Column).HasMaxLength(DocumentArtifact.Sha256Length);
            revision.Property(row => row.ArtifactMediaType).HasMaxLength(DocumentArtifact.MaximumMediaTypeLength);
            revision.Property(row => row.ArtifactRendererVersion).HasMaxLength(TextLength);
            revision.Property(row => row.ArtifactRetentionPolicyId).HasMaxLength(DocumentArtifact.MaximumMediaTypeLength);
            revision.Property(row => row.VoidReason).HasMaxLength(DocumentArtifact.MaximumMediaTypeLength);
            revision.Property<bool?>(ActiveFinalizedColumn).HasComputedColumnSql(
                $"CASE WHEN \"Status\" = '{nameof(DocumentLifecycleStatus.Finalized)}' THEN TRUE ELSE NULL END", stored: true);
            revision.HasIndex(row => new { row.LineageId, row.Number }).HasUniqueRule(RevisionNumberRule);
            revision.HasIndex(row => row.ReplacesRevisionId).HasUniqueRule(ReplacementRule);
            revision.HasIndex(row => row.RetentionExpiresAt).HasFilter($"\"{FinalizedAtColumn}\" IS NULL");
        });
        if (storage.MapArtifactBodies)
        {
            ConfigureArtifactBodies(modelBuilder);
        }
    }

    private void ConfigureArtifactBodies(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DocumentArtifactBodyRow>(body =>
        {
            body.ToTable(storage.ArtifactBodiesTable, storage.ArtifactBodiesSchema, table => table.HasCheckConstraint(
                $"CK_{storage.ArtifactBodiesTable}_ContentLength", $"octet_length(\"{ArtifactBodyContentColumn}\") > 0"));
            body.HasKey(row => row.RevisionId).HasUniqueRule(ArtifactBodyRule);
            body.Property(row => row.RevisionId).HasColumnName(ArtifactBodyRevisionIdColumn).ValueGeneratedNever();
            body.Property(row => row.Content).HasColumnName(ArtifactBodyContentColumn).IsRequired();
            body.HasOne<DocumentRevisionRow>().WithOne().HasForeignKey<DocumentArtifactBodyRow>(row => row.RevisionId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
