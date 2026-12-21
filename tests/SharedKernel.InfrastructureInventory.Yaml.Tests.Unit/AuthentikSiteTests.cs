using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the declared identity provider and its dedicated PostgreSQL storage.</summary>
public sealed class AuthentikSiteTests
{
    [Fact]
    public async Task Reads_the_identity_server_with_its_reviewed_blueprint_and_confidential_client()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml");
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Act
        var service = result.ShouldBeSuccess().Services.OfType<AuthentikService>().ShouldHaveSingleItem();

        // Assert
        service.Id.ShouldBe("identity");
        service.Identity.Applications.ShouldHaveSingleItem().ClientId.ShouldBe("notebook-client");
        var files = await AuthentikBlueprintFiles.Read(Path.GetDirectoryName(path)!, service, TestContext.Current.CancellationToken);
        files.ShouldBeSuccess()["lab-identity.yaml"].ShouldContain("!Env AK_NOTEBOOK_SECRET", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("system/bootstrap.yaml")]
    [InlineData("system/providers-oauth2.yaml")]
    [InlineData("default/flow-default-authentication-flow.yaml")]
    [InlineData("default/flow-default-provider-authorization-implicit-consent.yaml")]
    [InlineData("default/flow-default-provider-invalidation.yaml")]
    public async Task Fresh_install_applies_required_native_blueprints_before_creating_the_operator(string dependency)
    {
        // Arrange
        var root = Path.Join(AppContext.BaseDirectory, "Sites");
        var loaded = await InventoryYamlReader.ReadFile(Path.Join(root, "authentik.yaml"), TestContext.Current.CancellationToken);
        var service = loaded.ShouldBeSuccess().Services.OfType<AuthentikService>().ShouldHaveSingleItem();
        var reviewed = await AuthentikBlueprintFiles.Read(root, service, TestContext.Current.CancellationToken);
        var blueprint = reviewed.ShouldBeSuccess().Values.ShouldHaveSingleItem();

        // Act
        var prerequisites = blueprint[..blueprint.IndexOf("model: authentik_core.group", StringComparison.Ordinal)];

        // Assert
        prerequisites.ShouldContain("model: authentik_blueprints.metaapplyblueprint", StringComparison.Ordinal);
        prerequisites.ShouldContain("identifiers: {path: " + dependency + "}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("digest")]
    [InlineData("encoding")]
    public async Task Refuses_blueprints_with_unreviewed_content(string fault)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var parsed = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml"), TestContext.Current.CancellationToken);
        var service = parsed.ShouldBeSuccess().Services.OfType<AuthentikService>().ShouldHaveSingleItem();
        byte[] bytes = [0xff, 0xff];
        var digest = fault == "encoding" ? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)) : new string('b', 64);
        var altered = service with { Identity = service.Identity with { Blueprints = [new("reviewed.yaml", digest)] } };
        if (fault != "missing")
        {
            await File.WriteAllBytesAsync(Path.Join(root.Path, "reviewed.yaml"), bytes, TestContext.Current.CancellationToken);
        }

        // Act
        var files = await AuthentikBlueprintFiles.Read(root.Path, altered, TestContext.Current.CancellationToken);

        // Assert
        files.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("externalUrl: https://identity.example.test/", "externalUrl: not-a-url")]
    [InlineData("clientId: notebook-client", "clientId: []")]
    [InlineData("variable: AK_ADMIN_PASSWORD", "variable: LD_PRELOAD")]
    [InlineData("httpPort: 9215", "httpPort: 9215\n  standby: true")]
    [InlineData("httpPort: 9215", "httpPort: 9215\n  standby: {systemIdentifier: invalid}")]
    [InlineData("adminEmail:", "unknownField:")]
    [InlineData("adminUsername: operator-example", "adminUsername: bad name")]
    [InlineData("adminUsername: operator-example\n", "")]
    public async Task Refuses_unknown_or_unusable_identity_inputs(string from, string to)
    {
        // Act
        var site = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml"), TestContext.Current.CancellationToken);

        // Assert
        InventoryYamlReader.Read(site.Replace(from, to, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }
}
