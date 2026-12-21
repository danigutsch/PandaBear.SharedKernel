using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Checks the actual published archive, both private dependencies and the selected host binding.</summary>
public sealed class PaperlessPublishTests
{
    [Fact]
    public async Task Publishes_separate_index_library_and_database_roots_without_export_credentials()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var site = Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml");

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", site, "--site-host", "lab-grove"]);

        // Assert
        exit.ShouldBe(0);
        var native = await File.ReadAllTextAsync(Path.Join(output.Path, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        var source = await InventoryYamlReader.ReadFile(site, TestContext.Current.CancellationToken);
        var inventory = source.ShouldBeSuccess();
        var result = InventoryComposeInspector.Images(inventory, "lab-grove", native);
        var approved = result.ShouldBeSuccess();
        approved.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["archive", "archive-broker", "archive-db"]);
        native.ShouldContain("ghcr.io/paperless-ngx/paperless-ngx@sha256:", StringComparison.Ordinal);
        native.ShouldContain("ff87138949ad9a46f32ff23bd6852b52ce024a13dffe9b4087be98292cdd3b4f", StringComparison.Ordinal);
        native.ShouldContain("192.0.2.86:9420:8000", StringComparison.Ordinal);
        native.ShouldContain("/srv/grove/filing/data", StringComparison.Ordinal);
        native.ShouldContain("/mnt/grove-library/filing/media", StringComparison.Ordinal);
        native.ShouldNotContain("passphrase", StringComparison.OrdinalIgnoreCase);
        native.ShouldNotContain("token", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Approves_the_restored_archive_at_its_own_address_and_preserves_a_literal_operator_email()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var output = new TemporaryDirectory();
        var sample = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), ct);
        var restored = sample.Replace("lab-grove", "lab-elm", StringComparison.Ordinal)
            .Replace("192.0.2.86", "198.51.100.87", StringComparison.Ordinal).Replace("9420", "9531", StringComparison.Ordinal)
            .Replace("/srv/grove/filing", "/srv/elm/restored", StringComparison.Ordinal)
            .Replace("/mnt/grove-library/filing", "/media/elm-archive", StringComparison.Ordinal)
            .Replace("registrar@example.test", "registrar$SLOT@example.test", StringComparison.Ordinal);
        var path = Path.Join(output.Path, "restored.yaml");
        await File.WriteAllTextAsync(path, restored, ct);

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", path, "--site-host", "lab-elm"]);

        // Assert
        exit.ShouldBe(0);
        var native = await File.ReadAllTextAsync(Path.Join(output.Path, "docker-compose.yaml"), ct);
        var site = InventoryYamlReader.Read(restored).ShouldBeSuccess();
        var original = InventoryYamlReader.Read(sample).ShouldBeSuccess();

        var approved = InventoryComposeInspector.Images(site, "lab-elm", native);

        approved.ShouldBeSuccess().Count.ShouldBe(3);
        native.ShouldContain("198.51.100.87:9531:8000", StringComparison.Ordinal);
        native.ShouldContain("registrar$$SLOT@example.test", StringComparison.Ordinal);
        InventoryComposeInspector.Images(original, "lab-grove", native).IsFailure.ShouldBeTrue();
        var interpolated = native.Replace("registrar$$SLOT", "registrar$SLOT", StringComparison.Ordinal);
        InventoryComposeInspector.Images(site, "lab-elm", interpolated).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Managed_publication_resolves_the_database_role_and_preserves_a_literal_owner_email()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var site = Path.Join(output.Path, "site.yaml");
        var source = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(site, source.Replace("registrar@example.test", "registrar$branch@example.test", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", site, "--site-host", "lab-grove"]);

        // Assert
        exit.ShouldBe(0);
        var native = await File.ReadAllTextAsync(Path.Join(output.Path, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        native.ShouldContain("POSTGRES_USER: \"paperless\"", StringComparison.Ordinal);
        native.ShouldContain("PAPERLESS_DBUSER: \"paperless\"", StringComparison.Ordinal);
        native.ShouldContain("registrar$$branch@example.test", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Local_persistent_resources_bind_the_expected_library_and_private_databases(bool disposable)
    {
        // Act
        var loaded = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);

        // Assert
        var site = loaded.ShouldBeSuccess();
        var declared = site.Services.OfType<PaperlessService>().ShouldHaveSingleItem();
        var archive = declared with { Settings = declared.Settings with { OcrLanguages = ["eng", "por"], OidcProviders = null } };
        var builder = DistributedApplication.CreateBuilder([]);

        SiteComposition.Add(builder, site with { Services = [archive] }, archive.Host, disposable);

        var web = builder.Resources.OfType<ContainerResource>().ShouldHaveSingleItem(resource => resource.Name == archive.Id);
        var mounts = web.Annotations.OfType<ContainerMountAnnotation>().ToArray();
        if (disposable)
        {
            mounts.ShouldBeEmpty();
        }
        else
        {
            mounts.ShouldHaveSingleItem(mount => mount.Target == "/run/paperless-library").IsReadOnly.ShouldBeTrue();
            mounts.ShouldHaveSingleItem(mount => mount.Target == "/usr/src/paperless/data").Source.ShouldBe(archive.StorageRoot + "/data");
            mounts.ShouldHaveSingleItem(mount => mount.Target == "/usr/src/paperless/media").Source.ShouldBe(archive.Library.Root + "/media");
        }
    }
}
