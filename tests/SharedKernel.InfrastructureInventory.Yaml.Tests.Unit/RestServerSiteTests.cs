namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the authenticated, append-only multitenant backup endpoint declared by a site.</summary>
public sealed class RestServerSiteTests
{
    [Fact]
    public async Task Reads_the_backup_endpoint_and_both_declared_accounts()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "rest-server.yaml");
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Act
        var service = result.ShouldBeSuccess().Services.ShouldHaveSingleItem();

        // Assert
        service.Id.ShouldBe("archives");
        service.StorageRoot.ShouldBe("/srv/hazel/archives");
    }

    [Theory]
    [InlineData("username: laptop", "username: archivist")]
    [InlineData("username: laptop", "username: '../archive'")]
    [InlineData("hashParameter: laptop-verifier", "hashParameter: archivist-verifier")]
    [InlineData("hashSecret: 'rest-server.sops.yaml#laptop'", "hashSecret: 'missing.sops.yaml#laptop'")]
    [InlineData("httpNetwork: transport", "httpNetwork: missing")]
    [InlineData("httpPort: 8342", "httpPort: 70000")]
    [InlineData("hashParameter:", "plaintextPassword:")]
    public async Task Rejects_ambiguous_accounts_and_misplaced_listeners(string from, string to)
    {
        // Act
        var yaml = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "rest-server.yaml"), TestContext.Current.CancellationToken);

        // Assert
        InventoryYamlReader.Read(yaml.Replace(from, to, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }
}
