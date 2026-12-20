using System.Security.Cryptography;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Exercises the retained placement's public publication and activation boundary.</summary>
public sealed class RetainedSyncthingPublishTests
{
    [Theory]
    [InlineData("publish", 0)]
    [InlineData("missing-input", 1)]
    [InlineData("run", 1)]
    public async Task Publishes_only_verified_dormant_resources(string operation, int expected)
    {
        // Arrange
        using var scratch = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var sample = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Fixtures", "retained-syncthing.yaml"), ct);
        var inventory = InventoryYamlReader.Read(sample).ShouldBeSuccess();
        var service = (RetainedSyncthingService)inventory.Services.ShouldHaveSingleItem();
        var peer = service.Folders[0].Devices[0];
        var xml = $"""
            <configuration version="52">
              <gui enabled="true"><user>custodian</user><password>$2b$10${new string('A', 53)}</password><apikey>{Guid.NewGuid():N}</apikey></gui>
              <device id="{service.DeviceId}"/><device id="{peer}"/>
              <folder id="collected" path="/synchronized/incoming" type="receiveonly"><device id="{service.DeviceId}"/><device id="{peer}"/></folder>
              <options><listenAddress>default</listenAddress></options>
            </configuration>
            """;
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(xml)));
        var path = Path.Join(scratch.Path, "site.yaml");
        await File.WriteAllTextAsync(path, sample.Replace(service.ConfigSha256, digest, StringComparison.Ordinal), ct);
        if (operation != "missing-input")
        {
            Directory.CreateDirectory(Path.Join(scratch.Path, "retained"));
            await File.WriteAllTextAsync(Path.Join(scratch.Path, service.ConfigPath), xml, ct);
        }

        string[] publish = operation == "run" ? [] : ["--operation", "publish", "--step", "publish", "--output-path", scratch.Path];

        // Act
        var exit = await AppHost.Run([.. publish, "--site", path, "--site-host", service.Host]);

        // Assert
        exit.ShouldBe(expected);
        var artifact = Path.Join(scratch.Path, "docker-compose.yaml");
        File.Exists(artifact).ShouldBe(expected == 0);
        if (expected == 0)
        {
            var compose = await File.ReadAllTextAsync(artifact, ct);
            InventoryComposeInspector.Images(InventoryYamlReader.Read(await File.ReadAllTextAsync(path, ct)).ShouldBeSuccess(), service.Host, compose).ShouldBeSuccess();
        }
    }
}
