using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Exercises validation directly for each deployment setting and the dependencies between services.</summary>
public sealed class ServiceDeclarationTests
{
    private static PostgresService Database => new("pg", "example-1", "/srv/pg", "repos", "db-password", "account.sops.yaml#password");
    private static ForgejoService Forgejo => new("git", "example-1", "/srv/git", "pg", "example-net", 8080);

    [Theory]
    [InlineData("owner", "team/project", "docs/README.md", "account.sops.yaml#apiRead", null)]
    [InlineData("absent", "team/project", "README.md", "account.sops.yaml#apiRead", "recipientGroup")]
    [InlineData("owner", "missing-owner", "README.md", "account.sops.yaml#apiRead", "repository")]
    [InlineData("owner", "team/project", "../config", "account.sops.yaml#apiRead", "path")]
    [InlineData("owner", "team/project", "docs//file", "account.sops.yaml#apiRead", "path")]
    [InlineData("owner", "team/project", "docs/./file", "account.sops.yaml#apiRead", "path")]
    [InlineData("owner", "team/project", "docs\\file", "account.sops.yaml#apiRead", "path")]
    [InlineData("owner", "team/project", "docs/\tfile", "account.sops.yaml#apiRead", "path")]
    [InlineData("owner", "team/project", "README.md", "absent.sops.yaml#apiRead", "tokenSecret")]
    [InlineData("owner", "team/project", "README.md", "account.sops.yaml#password", "tokenSecret")]
    public void Backup_policy_requires_declared_custody_and_an_independent_protected_repository_read(string group, string repository, string path, string credential, string? invalid)
    {
        // Arrange
        var forge = Forgejo with { Backup = new ForgejoBackupPolicy(group, repository, path, credential) };

        // Act
        var validation = InventoryValidator.Validate(InventoryFixture.WithServices(Database, forge));

        // Assert
        if (invalid is null)
        {
            validation.Status.ShouldBe(ResultStatus.Ok);
        }
        else
        {
            validation.ValidationErrors().Keys.ShouldContain("services[1].backup." + invalid);
        }
    }

    [Fact]
    public void Accepts_a_colocated_database_and_independent_clone_endpoints()
    {
        // Arrange
        var service = Forgejo with { ExternalUrl = new Uri("https://git.example.test/forge/"), Ssh = new("example-net", "git.example.test", 9022) };

        // Act
        var inventory = InventoryFixture.WithServices(service, Database);

        // Assert
        InventoryValidator.Validate(inventory).Status.ShouldBe(ResultStatus.Ok);
        Database.ComposePasswordVariable.ShouldBe("DB_PASSWORD");
        service.Ssh.Host.ShouldBe("git.example.test");
    }

    [Fact]
    public void Requires_unique_services_with_declared_hosts_and_dedicated_databases()
    {
        // Arrange
        var invalid = InventoryFixture.WithServices(Database, Forgejo, Forgejo, Forgejo with { Host = "missing", Database = "absent" });

        // Act
        var fields = InventoryValidator.Validate(invalid).ValidationErrors().Keys;

        // Assert
        fields.ShouldContain("services[2].id");
        fields.ShouldContain("services[2].database");
        fields.ShouldContain("services[3].host");
    }

    [Theory]
    [InlineData("/srv/pg/child")]
    [InlineData("/srv")]
    [InlineData("/srv/pg")]
    [InlineData("relative")]
    [InlineData("/srv/../data")]
    [InlineData("/srv//data")]
    [InlineData("/srv/$project")]
    public void Rejects_unsafe_or_overlapping_storage(string path)
    {
        // Act
        var invalid = InventoryFixture.WithServices(Database, Forgejo with { StorageRoot = path });

        // Assert
        InventoryValidator.Validate(invalid).ValidationErrors().Keys.ShouldContain("services[1].storageRoot");
    }

    [Theory]
    [InlineData("-git")]
    [InlineData("g--it")]
    [InlineData("git-")]
    [InlineData("gi_t")]
    [InlineData("compose")]
    [InlineData("")]
    public void Rejects_unusable_resource_names(string name)
    {
        // Act
        var invalid = InventoryFixture.WithServices(Database, Forgejo with { Id = name });

        // Assert
        InventoryValidator.Validate(invalid).ValidationErrors().Keys.ShouldContain("services[1].id");
    }

    [Theory]
    [InlineData("/git")]
    [InlineData("ftp://git.example.test/")]
    [InlineData("http://git.example.test:0/")]
    [InlineData("https://git.example.test/?a=b")]
    [InlineData("https://git.example.test/#fragment")]
    [InlineData("https://git.example.test/$HOST")]
    public void Rejects_unsafe_advertised_addresses(string candidate)
    {
        // Act
        var invalid = InventoryFixture.WithServices(Database, Forgejo with { ExternalUrl = new Uri(candidate, UriKind.RelativeOrAbsolute) });

        // Assert
        InventoryValidator.Validate(invalid).ValidationErrors().Keys.ShouldContain("services[1].externalUrl");
    }

    [Fact]
    public void Rejects_invalid_database_names_parameters_and_credential_selectors()
    {
        // Arrange
        var invalid = InventoryFixture.WithServices(Database with { DatabaseName = "unsafe-name", PasswordParameter = "pg-db", PasswordSecret = "other.sops.yaml#password" });

        // Act
        var fields = InventoryValidator.Validate(invalid).ValidationErrors().Keys;

        // Assert
        fields.ShouldContain("services[0].databaseName");
        fields.ShouldContain("services[0].passwordParameter");
        fields.ShouldContain("services[0].passwordSecret");
    }

    [Fact]
    public void Rejects_missing_networks_invalid_clone_hosts_and_port_conflicts()
    {
        // Arrange
        var invalid = InventoryFixture.WithServices(Database, Forgejo with
        {
            HttpNetwork = "absent",
            Ssh = new("example-net", "invalid/host", 8080),
            ExternalUrl = new Uri("https://user:password@git.example.test/")
        });

        // Act
        var fields = InventoryValidator.Validate(invalid).ValidationErrors().Keys;

        // Assert
        fields.ShouldContain("services[1].httpNetwork");
        fields.ShouldContain("services[1].ssh.host");
        fields.ShouldContain("services[1].ssh.port");
        fields.ShouldContain("services[1].externalUrl");
    }
}
