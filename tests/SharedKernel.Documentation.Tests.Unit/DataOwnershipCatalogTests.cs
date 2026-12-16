namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Exercises the <c>data-ownership</c> block kind that reads its facts from a JSON catalog.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DocumentationGenerationCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class DataOwnershipCatalogTests
{
    [Fact]
    public void Renders_the_catalog_and_detects_drift_in_check_mode()
    {
        // Arrange
        using var workspace = OwnershipCatalogFiles.Workspace(OwnershipCatalogFiles.Catalog());

        // Act
        var stale = OwnershipCatalogFiles.Run(workspace, checkOnly: true);
        var updated = OwnershipCatalogFiles.Run(workspace, checkOnly: false);
        var current = OwnershipCatalogFiles.Run(workspace, checkOnly: true);
        var rendered = workspace.ReadArchitectureDoc("ownership.md");

        // Assert
        stale.ChangedFiles.ShouldBe(["docs/architecture/ownership.md"]);
        updated.ChangedFiles.ShouldBe(["docs/architecture/ownership.md"]);
        current.ChangedFiles.ShouldBeEmpty();
        rendered.ShouldContain("""
            flowchart LR
                subgraph boundary_data["Records"]
                    RoomLedger["VenueDbContext<br/>Venue, venuedb, Implemented<br/>rooms.reservation, Domain, Operational, Personal"]
                end
                subgraph boundary_venue["Venue operations"]
                    WelcomeDesk["Welcome desk<br/>Audience: data, venue<br/>Implemented"]
                end
                WelcomeDesk -->|"reads and writes"| RoomLedger
            ```
            """, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"boundary\": \"venue\", \"audiences\"", "\"boundary\": \"vanished\", \"audiences\"", "WelcomeDesk")]
    [InlineData("\"state\": \"implemented\" }\n  ],\n  \"stores\"", "\"state\": \"retired\" }\n  ],\n  \"stores\"", "WelcomeDesk")]
    [InlineData("\"consumers\": [\"WelcomeDesk\"]", "\"consumers\": [\"Elsewhere\"]", "RoomLedger")]
    [InlineData("\"role\": \"domain\"", "\"role\": \"mystery\"", "RoomLedger")]
    [InlineData("\"dataClasses\": [\"operational\", \"personal\"]", "\"dataClasses\": [\"unlabelled\"]", "RoomLedger")]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 2", "schema version 2")]
    public void Refuses_a_catalog_whose_references_do_not_resolve(string original, string replacement, string expected)
    {
        // Arrange
        var catalog = OwnershipCatalogFiles.Catalog();
        catalog.ShouldContain(original, StringComparison.Ordinal);
        using var workspace = OwnershipCatalogFiles.Workspace(catalog.Replace(original, replacement, StringComparison.Ordinal));

        // Act
        var act = () => OwnershipCatalogFiles.Run(workspace, checkOnly: false);

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain(expected, StringComparison.Ordinal);
        workspace.ReadArchitectureDoc("ownership.md").ShouldContain("stale", StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_catalog_that_is_not_JSON_or_missing_a_required_member()
    {
        // Arrange
        using var broken = OwnershipCatalogFiles.Workspace("{ \"schemaVersion\": 1 ");
        using var incomplete = OwnershipCatalogFiles.Workspace("{ \"schemaVersion\": 1 }");

        // Act
        var brokenRun = () => OwnershipCatalogFiles.Run(broken, checkOnly: true);
        var incompleteRun = () => OwnershipCatalogFiles.Run(incomplete, checkOnly: true);

        // Assert
        brokenRun.ShouldThrow<InvalidOperationException>().Message.ShouldContain("not valid", StringComparison.Ordinal);
        incompleteRun.ShouldThrow<InvalidOperationException>().Message.ShouldContain("not valid", StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_block_without_a_source_path()
    {
        // Arrange
        using var workspace = OwnershipCatalogFiles.Workspace(OwnershipCatalogFiles.Catalog());
        workspace.WriteConfig(OwnershipCatalogFiles.Config.Replace(", \"sourcePath\": \"docs/architecture/catalog.json\"", string.Empty, StringComparison.Ordinal));

        // Act
        var act = () => OwnershipCatalogFiles.Run(workspace, checkOnly: true);

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain("sourcePath", StringComparison.Ordinal);
    }
}
