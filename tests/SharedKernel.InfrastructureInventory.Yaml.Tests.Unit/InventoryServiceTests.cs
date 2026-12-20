using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the versioned service placement and dependency contract.</summary>
public sealed class InventoryServiceTests
{
    private const string Site = """
        schemaVersion: 1
        hosts: [{id: node, roles: [], addresses: [{network: lab, value: 192.0.2.41}], hardwareFacts: {}}]
        networks: [{id: lab}]
        roles: []
        recipientGroups:
          - id: users
            shared: false
            admins: []
            owners: [age1pz4srxz4yn6h4puyx9mgzk63pn4tuhyla67rrglluyqjnlhyz5sqx2vc4h]
        secrets: [{path: example.sops.yaml, recipientGroup: users}]
        services:
          - {id: git, type: forgejo, host: node, storageRoot: /mnt/git, database: pg, httpNetwork: lab, httpPort: 8041}
          - {id: pg, type: postgres, host: node, storageRoot: /mnt/pg, databaseName: repos, passwordParameter: db-access, passwordSecret: example.sops.yaml#password}
        """;

    [Fact]
    public void Reads_the_site_services_independently_of_declaration_order()
    {
        // Arrange
        var site = InventoryYamlReader.Read(Site).ShouldBeSuccess();

        // Act
        var database = site.Services.OfType<PostgresService>().ShouldHaveSingleItem();

        // Assert
        database.PasswordParameter.ShouldBe("db-access");
        database.PasswordSecret.ShouldBe("example.sops.yaml#password");
        database.ComposePasswordVariable.ShouldBe("DB_ACCESS");
        site.Services.OfType<ForgejoService>().ShouldHaveSingleItem().HttpPort.ShouldBe(8041);
    }

    [Theory]
    [InlineData("users", "owner/project", "docs/README.md", "example.sops.yaml#token", true)]
    [InlineData("missing", "owner/project", "docs/README.md", "example.sops.yaml#token", false)]
    [InlineData("users", "owner/../project", "docs/README.md", "example.sops.yaml#token", false)]
    [InlineData("users", "owner/project", "../config", "example.sops.yaml#token", false)]
    [InlineData("users", "owner/project", "README.md", "other.sops.yaml#token", false)]
    [InlineData("users", "owner/project", "README.md", "example.sops.yaml#password", false)]
    public void Checks_archive_custody_and_private_readback_references(string group, string repository, string path, string token, bool valid)
    {
        // Arrange
        var policy = $"backup: {{recipientGroup: {group}, repository: {repository}, path: {path}, tokenSecret: {token}}}";

        // Act
        var yaml = Site.Replace("httpPort: 8041}", "httpPort: 8041, " + policy + "}", StringComparison.Ordinal);

        // Assert
        InventoryYamlReader.Read(yaml).IsSuccess.ShouldBe(valid);
    }

    [Theory]
    [InlineData("https://git.example.test/", true)]
    [InlineData("http://git.example.test:8080/forge", true)]
    [InlineData("/forge", false)]
    [InlineData("file:///tmp/forge", false)]
    [InlineData("https://user:credential@git.example.test/", false)]
    [InlineData("https://git.example.test/?credential=secret", false)]
    [InlineData("https://git.example.test/#fragment", false)]
    [InlineData("https://git.example.test/$SECRETVAR/", false)]
    public void Validates_advertised_HTTP_addresses(string candidate, bool accepted)
    {
        // Arrange
        var site = Site.Replace("httpPort: 8041}", $"httpPort: 8041, externalUrl: '{candidate}'" + "}", StringComparison.Ordinal);

        // Act
        var result = InventoryYamlReader.Read(site);

        // Assert
        result.IsSuccess.ShouldBe(accepted);
        if (!accepted)
        {
            result.ErrorDetails!.Detail.ShouldNotContain(candidate, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("example.sops.yaml#password", "missing.sops.yaml#password")]
    [InlineData("example.sops.yaml#password", "literal-value")]
    [InlineData("httpPort: 8041}", "httpPort: 8041, ssh: {network: lab, host: example.test, port: 8041}}")]
    [InlineData("httpPort: 8041}", "httpPort: 8041, ssh: {network: missing, host: example.test, port: 9022}}")]
    [InlineData("id: git", "id: compose")]
    [InlineData("database: pg", "database: missing")]
    [InlineData("host: node", "host: missing")]
    [InlineData("/mnt/pg", "/mnt/git/nested")]
    [InlineData("type: forgejo", "type: unknown")]
    [InlineData("httpPort: 8041", "httpPort: 0")]
    [InlineData("passwordParameter: db-access", "password: literal")]
    [InlineData("id: git", "id: pg-db")]
    public void Rejects_unsupported_or_conflicting_declarations(string search, string replacement)
    {
        // Act, Assert
        InventoryYamlReader.Read(Site.Replace(search, replacement, StringComparison.Ordinal)).Status.ShouldBe(ResultStatus.Invalid);
    }
}
