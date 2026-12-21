using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Exercises the installed Authentik blueprint and both writer roles in native Compose.</summary>
public sealed class AuthentikPublishTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Both_local_roles_share_storage_and_read_only_certificates(bool disposable)
    {
        // Arrange
        var root = Path.Join(AppContext.BaseDirectory, "Sites");

        // Act
        var loaded = await InventoryYamlReader.ReadFile(Path.Join(root, "authentik.yaml"), TestContext.Current.CancellationToken);

        // Assert
        var site = loaded.ShouldBeSuccess();
        var identity = site.Services.OfType<AuthentikService>().ShouldHaveSingleItem();
        var reviewed = await AuthentikBlueprintFiles.Read(root, identity, TestContext.Current.CancellationToken);
        var files = reviewed.ShouldBeSuccess();
        var builder = DistributedApplication.CreateBuilder([]);

        using var configuration = new TemporaryDirectory();
        SiteComposition.Add(builder, site, identity.Host, disposable, new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal) { [identity.Id] = files }, configuration.Path);

        var native = builder.Resources.OfType<ContainerResource>().Where(container => container.Name == identity.Id || container.Name == identity.Id + "-worker").ToArray();
        native.Length.ShouldBe(2);
        var storage = native[0].Annotations.OfType<ContainerMountAnnotation>().Where(mount => mount.Target != "/blueprints/local").ToArray();
        var other = native[1].Annotations.OfType<ContainerMountAnnotation>().Where(mount => mount.Target != "/blueprints/local").ToArray();
        storage.Select(mount => mount.Source).ToArray().ShouldBe(other.Select(mount => mount.Source).ToArray());
        storage.ShouldHaveSingleItem(mount => mount.Target == "/certs").IsReadOnly.ShouldBeTrue();
        var data = storage.ShouldHaveSingleItem(mount => mount.Target == "/data").Source.ShouldNotBeNull();
        if (disposable)
        {
            data.ShouldStartWith(identity.Id + "-", StringComparison.Ordinal);
        }
        else
        {
            data.ShouldBe(identity.StorageRoot + "/data");
        }
    }

    [Fact]
    public async Task Standby_requires_a_preseeded_replica_before_the_database_entrypoint_can_run()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var original = Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml");
        var site = Path.Join(output.Path, "standby.yaml");
        var contents = await File.ReadAllTextAsync(original, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(site, contents + "  standby: {systemIdentifier: '5917538123951982639'}\n", TestContext.Current.CancellationToken);
        var directory = Directory.CreateDirectory(Path.Join(output.Path, "authentik"));
        File.Copy(Path.Join(AppContext.BaseDirectory, "Sites", "authentik", "lab-identity.yaml"), Path.Join(directory.FullName, "lab-identity.yaml"));
        var result = Path.Join(output.Path, "published");

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", result, "--site", site, "--site-host", "lab-cedar"]);

        // Assert
        exit.ShouldBe(0);
        var compose = await File.ReadAllTextAsync(Path.Join(result, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("standby.signal", StringComparison.Ordinal);
        compose.ShouldContain("pg_controldata", StringComparison.Ordinal);
        compose.ShouldContain("5917538123951982639", StringComparison.Ordinal);
        compose.ShouldContain("profiles:", StringComparison.Ordinal);
        var parsed = await InventoryYamlReader.ReadFile(site, TestContext.Current.CancellationToken);
        var inventory = parsed.ShouldBeSuccess();
        var inspected = InventoryComposeInspector.Images(inventory, "lab-cedar", compose);
        inspected.ShouldBeSuccess().Keys.Order(StringComparer.Ordinal).ToArray()
            .ShouldBe(["identity", "identity-db", "identity-worker"]);
    }

    [Fact]
    public async Task Preserves_a_literal_dollar_in_the_declared_operator_email()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var original = Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml");
        var site = Path.Join(output.Path, "literal-email.yaml");
        var description = await File.ReadAllTextAsync(original, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(site, description.Replace("owner@example.test", "ops$ACCOUNT@example.test", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var directory = Directory.CreateDirectory(Path.Join(output.Path, "authentik"));
        File.Copy(Path.Join(AppContext.BaseDirectory, "Sites", "authentik", "lab-identity.yaml"), Path.Join(directory.FullName, "lab-identity.yaml"));
        var result = Path.Join(output.Path, "published");

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", result, "--site", site, "--site-host", "lab-cedar"]);

        // Assert
        exit.ShouldBe(0);
        var compose = await File.ReadAllTextAsync(Path.Join(result, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("ops$$ACCOUNT@example.test", StringComparison.Ordinal);
        var loaded = await InventoryYamlReader.ReadFile(site, TestContext.Current.CancellationToken);
        var inventory = loaded.ShouldBeSuccess();
        var approved = InventoryComposeInspector.Images(inventory, "lab-cedar", compose);
        approved.ShouldBeSuccess();
        var interpolated = compose.Replace("ops$$ACCOUNT@example.test", "ops$ACCOUNT@example.test", StringComparison.Ordinal);
        InventoryComposeInspector.Images(inventory, "lab-cedar", interpolated).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Publishes_the_reviewed_site_blueprint_for_both_identity_writers()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var site = Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml");

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", site, "--site-host", "lab-cedar"]);

        // Assert
        exit.ShouldBe(0);
        var compose = await File.ReadAllTextAsync(Path.Join(output.Path, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("identity-worker:", StringComparison.Ordinal);
        compose.ShouldContain("ghcr.io/goauthentik/server@sha256:", StringComparison.Ordinal);
        compose.ShouldContain("192.0.2.69:9215:9000", StringComparison.Ordinal);
        var loaded = await InventoryYamlReader.ReadFile(site, TestContext.Current.CancellationToken);
        var inventory = loaded.ShouldBeSuccess();
        var inspected = InventoryComposeInspector.Images(inventory, "lab-cedar", compose);
        inspected.ShouldBeSuccess().Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["identity", "identity-db", "identity-worker"]);
        var identity = inventory.Services.OfType<AuthentikService>().ShouldHaveSingleItem();
        var standby = inventory with { Services = [.. inventory.Services.OfType<PostgresService>(), identity with { StandbySystemIdentifier = "5917538123951982639" }] };
        InventoryComposeInspector.Images(standby, "lab-cedar", compose).IsFailure.ShouldBeTrue();
        identity.Credentials.Select(item => item.Parameter).ToArray().ShouldBe(
            new[] { identity.Identity.SigningKey.Parameter }.Concat(identity.Identity.Bindings.Select(item => item.Password.Parameter)).ToArray());
        var blueprint = Directory.EnumerateFiles(output.Path, "lab-identity.yaml", SearchOption.AllDirectories).ShouldHaveSingleItem();
        var original = Path.Join(Path.GetDirectoryName(site)!, "authentik", "lab-identity.yaml");
        var publishedBytes = await File.ReadAllBytesAsync(blueprint, TestContext.Current.CancellationToken);
        publishedBytes.ShouldBe(await File.ReadAllBytesAsync(original, TestContext.Current.CancellationToken));
        compose.ShouldContain("/blueprints/local", StringComparison.Ordinal);
        compose.ShouldContain("${IDENTITY_TOKEN}", StringComparison.Ordinal);
        compose.ShouldNotContain("docker.sock", StringComparison.Ordinal);
    }
}
