namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the public site reader with two independently pinned file synchronization nodes.</summary>
public sealed class SyncthingSiteTests
{
    [Theory]
    [InlineData("sendonly")]
    [InlineData("receiveonly")]
    [InlineData("sendreceive")]
    public async Task Writes_the_declared_native_folder_mode(string mode)
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "syncthing.yaml");
        var yaml = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var site = InventoryYamlReader.Read(yaml.Replace("directory: incoming", "directory: incoming\n        mode: " + mode, StringComparison.Ordinal))
            .ShouldBeSuccess();

        // Act
        var native = System.Xml.Linq.XElement.Parse(SyncthingConfiguration.Render((SyncthingService)site.Services[0]));

        // Assert
        native.Elements("folder").ShouldHaveSingleItem().Attribute("type")!.Value.ShouldBe(mode);
    }

    [Fact]
    public async Task Reads_two_pinned_peers_with_different_storage_and_listeners()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "syncthing.yaml");

        // Act
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var site = result.ShouldBeSuccess();
        site.Services.Select(service => (service.Id, service.Host, service.StorageRoot)).ToArray()
            .ShouldBe([("amber-sync", "amber", "/srv/amber/synchronization"), ("indigo-sync", "indigo", "/srv/indigo/synchronization")]);
    }

    [Theory]
    [InlineData("tcp://198.51.100.59:22159", "dynamic")]
    [InlineData("tcp://198.51.100.59:22159", "tcp://user@192.0.2.1:22000")]
    [InlineData("tcp://198.51.100.59:22159", "tcp://192.0.2.1:22000/other")]
    [InlineData("directory: incoming", "directory: ../state")]
    [InlineData("keyParameter: amber-key", "keyParameter: amber-cert")]
    [InlineData("keySecret: sync.sops.yaml#amber.key", "keySecret: unavailable.sops.yaml#amber.key")]
    [InlineData("KQOH3AR", "KQOH3AA")]
    public async Task Refuses_invalid_device_pins_addresses_storage_and_secret_refs(string original, string replacement)
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "syncthing.yaml");

        // Act
        var yaml = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        // Assert
        InventoryYamlReader.Read(yaml.Replace(original, replacement, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Refuses_unknown_or_duplicate_folder_members()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "syncthing.yaml");
        var yaml = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        const string device = "2C6GTTU-OERDITB-PWNX5Y6-7MWXYKS-MZW35FC-6IQL5JW-6Y4AK35-QNH2GAV";

        // Act, Assert
        InventoryYamlReader.Read(yaml.Replace("devices: [" + device + "]", "devices: [" + device + ", " + device + "]", StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
        InventoryYamlReader.Read(yaml.Replace("devices: [" + device + "]", "devices: [OASIYEH-WUYYX4U-2IJQGU6-LP3ILJ4-TDCCPDT-XQEKXBY-UQ4M6X4-VJDXEQF]", StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }
}
