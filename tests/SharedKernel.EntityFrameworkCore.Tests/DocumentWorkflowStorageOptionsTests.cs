using Microsoft.Extensions.DependencyInjection;
using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests that a host decides whether and where the workflow maps the artifact body table.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.DocumentWorkflowCapability)]
public sealed class DocumentWorkflowStorageOptionsTests
{
    [Fact]
    public async Task The_default_model_maps_the_body_table_in_the_workflow_schema()
    {
        // Arrange
        await using var provider = DocumentWorkflowModelProbe.Build(null);

        // Act
        var tables = DocumentWorkflowModelProbe.ReadTables(provider);

        // Assert
        tables.ShouldContain("document_workflow.artifact_bodies");
        provider.GetService<IDocumentArtifactStore>().ShouldBeOfType<DocumentArtifactStore<DocumentWorkflowStorageTestContext>>();
    }

    [Fact]
    public async Task A_configured_body_table_is_the_only_body_table_in_the_model()
    {
        // Arrange
        await using var provider = DocumentWorkflowModelProbe.Build(options =>
        {
            options.ArtifactBodiesSchema = "host_documents";
            options.ArtifactBodiesTable = "document_bodies";
        });

        // Act
        var tables = DocumentWorkflowModelProbe.ReadTables(provider);
        var sql = DocumentWorkflowModelProbe.GenerateSql(provider);

        // Assert
        tables.ShouldContain("host_documents.document_bodies");
        tables.ShouldNotContain(table => table.EndsWith("artifact_bodies", StringComparison.Ordinal));
        sql.ShouldContain("CREATE TABLE host_documents.document_bodies", StringComparison.Ordinal);
        sql.ShouldContain("CONSTRAINT \"CK_document_bodies_ContentLength\" CHECK (octet_length(\"Content\") > 0)", StringComparison.Ordinal);
        sql.ShouldNotContain("artifact_bodies", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_that_owns_its_body_table_can_leave_the_workflow_without_one()
    {
        // Arrange
        await using var provider = DocumentWorkflowModelProbe.Build(options => options.MapArtifactBodies = false);

        // Act
        var tables = DocumentWorkflowModelProbe.ReadTables(provider);
        var sql = DocumentWorkflowModelProbe.GenerateSql(provider);

        // Assert
        tables.ShouldNotContain(table => table.Contains("bodies", StringComparison.Ordinal));
        tables.ShouldContain("document_workflow.revisions");
        sql.ShouldNotContain("bodies", StringComparison.Ordinal);
        provider.GetService<IDocumentArtifactStore>().ShouldBeNull();
        provider.GetService<DocumentArtifactReader<DocumentWorkflowStorageTestContext>>().ShouldBeNull();
    }

    [Theory]
    [InlineData("", "bodies")]
    [InlineData("  ", "bodies")]
    [InlineData("host_documents", "")]
    [InlineData("host_documents", " ")]
    public void A_blank_schema_or_table_is_refused(string schema, string table)
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var registration = () => services.AddDocumentWorkflowStorage<DocumentWorkflowStorageTestContext>(options =>
        {
            options.ArtifactBodiesSchema = schema;
            options.ArtifactBodiesTable = table;
        });

        // Assert
        registration.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_name_longer_than_sixty_three_characters_is_refused()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var registration = () => services.AddDocumentWorkflowReader<DocumentWorkflowStorageTestContext>(
            options => options.ArtifactBodiesTable = new string('a', 64));

        // Assert
        registration.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void The_storage_registration_requires_a_configuration_delegate()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var registration = () => services.AddDocumentWorkflowStorage<DocumentWorkflowStorageTestContext>(null!);

        // Assert
        registration.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("configureStorage");
    }
}
