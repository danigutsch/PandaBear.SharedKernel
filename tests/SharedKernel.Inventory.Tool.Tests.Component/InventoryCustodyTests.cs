namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the whole inventory command tree takes the credentials options of the shared custody.</summary>
public sealed class InventoryCustodyTests
{
    private const string Map = "version: 1\ncredentials:\n  FIXTURE_TOKEN:\n    secret: secrets/app.sops.yaml#service.token\n";

    [Fact]
    public async Task The_whole_command_tree_takes_the_options_and_a_command_that_references_nothing_decrypts_nothing()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        store.Write("credentials.yml", Map);
        var site = Path.Join(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab", "site.yaml");

        // Act
        var run = await InventoryCommandHarness.Capture(InventoryCommandLine.Create(store.Tools).Parse(["validate", "--site", site, "--credentials", Path.Join(store.Root, "credentials.yml"), "--credentials-identity", store.Identity]));

        // Assert
        run.ShouldSucceed();
        store.Sops.Asked.ShouldBeEmpty();
    }
}
