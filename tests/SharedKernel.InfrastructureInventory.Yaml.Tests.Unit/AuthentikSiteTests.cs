using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests;

/// <summary>Exercises the declared identity provider and its dedicated PostgreSQL storage.</summary>
public sealed class AuthentikSiteTests
{
    [Fact]
    public async Task Reads_the_identity_server_with_its_reviewed_blueprint_and_confidential_client()
    {
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml");
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        var service = result.ShouldBeSuccess().Services.OfType<AuthentikService>().ShouldHaveSingleItem();
        service.Id.ShouldBe("identity");
        service.Identity.Applications.ShouldHaveSingleItem().ClientId.ShouldBe("notebook-client");
        var files = await AuthentikBlueprintFiles.Read(Path.GetDirectoryName(path)!, service, TestContext.Current.CancellationToken);
        files.ShouldBeSuccess()["lab-identity.yaml"].ShouldContain("!Env AK_NOTEBOOK_SECRET", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("digest")]
    [InlineData("encoding")]
    public async Task Refuses_blueprints_with_unreviewed_content(string fault)
    {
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

        var files = await AuthentikBlueprintFiles.Read(root.Path, altered, TestContext.Current.CancellationToken);

        files.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("externalUrl: https://identity.example.test/", "externalUrl: not-a-url")]
    [InlineData("clientId: notebook-client", "clientId: []")]
    [InlineData("variable: AK_ADMIN_PASSWORD", "variable: LD_PRELOAD")]
    [InlineData("httpPort: 9215", "httpPort: 9215\n  standby: true")]
    [InlineData("httpPort: 9215", "httpPort: 9215\n  standby: {systemIdentifier: invalid}")]
    [InlineData("adminEmail:", "unknownField:")]
    public async Task Refuses_unknown_or_unusable_identity_inputs(string from, string to)
    {
        var site = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml"), TestContext.Current.CancellationToken);

        InventoryYamlReader.Read(site.Replace(from, to, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }
}
