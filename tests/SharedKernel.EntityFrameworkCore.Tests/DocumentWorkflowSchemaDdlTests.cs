using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.EntityFrameworkCore.Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests the PostgreSQL DDL that the document workflow model generates, without a database server.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.DocumentWorkflowCapability)]
public sealed class DocumentWorkflowSchemaDdlTests
{
    [Fact]
    public async Task The_model_creates_the_body_table_and_the_generated_finalized_column()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddNpgsqlConstraintViolationParser();
        services.AddDocumentWorkflowReader<DocumentWorkflowStorageTestContext>();
        services.AddDbContext<DocumentWorkflowStorageTestContext>(options => options.UseNpgsql("Host=localhost;Database=offline").EnableServiceProviderCaching(false));
        await using var provider = services.BuildServiceProvider();
        await using var context = provider.GetRequiredService<DocumentWorkflowStorageTestContext>();
        var model = context.GetService<IDesignTimeModel>().Model;
        var differ = context.GetService<IMigrationsModelDiffer>();
        var generator = context.GetService<IMigrationsSqlGenerator>();

        // Act
        var operations = differ.GetDifferences(null, model.GetRelationalModel());
        var sql = string.Join("\n", generator.Generate(operations, model).Select(command => command.CommandText));

        // Assert
        sql.ShouldContain("CREATE TABLE document_workflow.artifact_bodies", StringComparison.Ordinal);
        sql.ShouldContain("\"RevisionId\" uuid NOT NULL", StringComparison.Ordinal);
        sql.ShouldContain("\"Content\" bytea NOT NULL", StringComparison.Ordinal);
        sql.ShouldContain("CONSTRAINT \"CK_artifact_bodies_ContentLength\" CHECK (octet_length(\"Content\") > 0)", StringComparison.Ordinal);
        sql.ShouldContain(
            "\"ActiveFinalized\" boolean GENERATED ALWAYS AS (CASE WHEN \"Status\" = 'Finalized' THEN TRUE ELSE NULL END) STORED",
            StringComparison.Ordinal);
        sql.ShouldContain("REFERENCES document_workflow.revisions (\"Id\") ON DELETE CASCADE", StringComparison.Ordinal);
        sql.ShouldNotContain("UQ_revisions_ActiveFinalizedLineage", StringComparison.Ordinal);
    }

    [Fact]
    public void The_migration_extensions_add_and_drop_the_deferrable_constraint()
    {
        // Arrange
        var up = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        var down = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");

        // Act
        up.AddSingleActiveFinalizedRevision();
        down.DropSingleActiveFinalizedRevision();

        // Assert
        var add = up.Operations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().ShouldHaveSingleItem().Sql;
        add.ShouldBe(
            "ALTER TABLE \"document_workflow\".\"revisions\"\nADD CONSTRAINT \"UQ_revisions_ActiveFinalizedLineage\"\n"
            + "UNIQUE (\"LineageId\", \"ActiveFinalized\")\nDEFERRABLE INITIALLY DEFERRED;");
        var drop = down.Operations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().ShouldHaveSingleItem().Sql;
        drop.ShouldBe("ALTER TABLE \"document_workflow\".\"revisions\"\nDROP CONSTRAINT \"UQ_revisions_ActiveFinalizedLineage\";");
    }

    [Fact]
    public void The_migration_extensions_require_a_builder()
    {
        // Arrange
        Func<object?> add = () => DocumentWorkflowMigrationBuilderExtensions.AddSingleActiveFinalizedRevision(null!);
        Func<object?> drop = () => DocumentWorkflowMigrationBuilderExtensions.DropSingleActiveFinalizedRevision(null!);

        // Act, Assert
        add.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("migrationBuilder");
        drop.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("migrationBuilder");
    }
}
