namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Builds the workspace, configuration and catalog that the data ownership tests share.</summary>
internal static class OwnershipCatalogFiles
{
    /// <summary>The generator configuration with one data ownership block.</summary>
    internal const string Config = """
        {
          "docsPath": "docs/architecture",
          "generatorName": "Venue.Tool",
          "blocks": [
            { "name": "ownership", "kind": "data-ownership", "targetPath": "ownership.md", "sourcePath": "docs/architecture/catalog.json" }
          ]
        }
        """;

    private const string Document = """
        # Venue operations

        <!-- generated:ownership:start -->
        stale
        <!-- generated:ownership:end -->
        """;

    /// <summary>Supports the data ownership tests.</summary>
    internal static DocumentationGenerationResult Run(TemporaryDocumentationWorkspace workspace, bool checkOnly) =>
        DocumentationGenerator.Run(workspace.RootPath, "docs/architecture/generated-diagrams.json", checkOnly);

    /// <summary>Supports the data ownership tests.</summary>
    internal static TemporaryDocumentationWorkspace Workspace(string catalog)
    {
        var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteArchitectureDoc("ownership.md", Document);
        workspace.WriteFile("docs/architecture/catalog.json", catalog);
        workspace.WriteConfig(Config);
        return workspace;
    }

    /// <summary>Supports the data ownership tests.</summary>
    internal static string Catalog() => """
        {
          "schemaVersion": 1,
          "boundaries": { "venue": "Venue operations", "data": "Records" },
          "lifecycle": { "implemented": "Implemented" },
          "dataClasses": { "operational": "Operational", "personal": "Personal" },
          "tableRoles": { "domain": "Domain" },
          "services": [
            { "id": "WelcomeDesk", "label": "Welcome desk", "boundary": "venue", "audiences": ["venue", "data"], "state": "implemented" }
          ],
          "stores": [
            {
              "id": "RoomLedger", "dbContext": "VenueDbContext", "database": "venuedb", "owner": "Venue",
              "access": "reads and writes", "boundary": "data", "state": "implemented",
              "consumers": ["WelcomeDesk"],
              "tables": [ { "schema": "rooms", "name": "reservation", "role": "domain", "dataClasses": ["operational", "personal"] } ]
            }
          ]
        }
        """;
}
