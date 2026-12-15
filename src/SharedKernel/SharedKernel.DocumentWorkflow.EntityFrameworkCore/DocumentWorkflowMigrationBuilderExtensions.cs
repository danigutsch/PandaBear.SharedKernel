using Microsoft.EntityFrameworkCore.Migrations;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>
/// Adds the database rule that EF Core cannot declare itself: a lineage has at most one finalized revision, checked when the
/// transaction commits so that finalizing a successor and superseding its predecessor can save together.
/// </summary>
public static class DocumentWorkflowMigrationBuilderExtensions
{
    /// <summary>
    /// Adds the deferrable unique constraint over the lineage and the generated <c>ActiveFinalized</c> column. Call it in the
    /// migration that creates the workflow tables, after the table operations, and call
    /// <see cref="DropSingleActiveFinalizedRevision"/> in the reverse migration before they are dropped.
    /// </summary>
    /// <param name="migrationBuilder">The migration builder.</param>
    /// <returns>The migration builder.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="migrationBuilder"/> is <see langword="null"/>.</exception>
    public static MigrationBuilder AddSingleActiveFinalizedRevision(this MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        _ = migrationBuilder.Sql(
            $"""
            ALTER TABLE "{DocumentWorkflowSchema.Schema}"."{DocumentWorkflowSchema.RevisionsTable}"
            ADD CONSTRAINT "{DocumentWorkflowSchema.ActiveFinalizedConstraint}"
            UNIQUE ("LineageId", "{DocumentWorkflowSchema.ActiveFinalizedColumn}")
            DEFERRABLE INITIALLY DEFERRED;
            """);
        return migrationBuilder;
    }

    /// <summary>Drops the constraint that <see cref="AddSingleActiveFinalizedRevision"/> adds.</summary>
    /// <param name="migrationBuilder">The migration builder.</param>
    /// <returns>The migration builder.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="migrationBuilder"/> is <see langword="null"/>.</exception>
    public static MigrationBuilder DropSingleActiveFinalizedRevision(this MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        _ = migrationBuilder.Sql(
            $"""
            ALTER TABLE "{DocumentWorkflowSchema.Schema}"."{DocumentWorkflowSchema.RevisionsTable}"
            DROP CONSTRAINT "{DocumentWorkflowSchema.ActiveFinalizedConstraint}";
            """);
        return migrationBuilder;
    }
}
