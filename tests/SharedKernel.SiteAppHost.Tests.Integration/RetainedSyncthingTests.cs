using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.SiteAppHost.Testing;

namespace SharedKernel.SiteAppHost.Tests.Integration;

/// <summary>Proves a dormant publication preserves the original device, native folder policy and data across replacement.</summary>
public sealed class RetainedSyncthingTests(SyncthingFixture fixture)
{
    [Fact]
    public async Task Published_retained_writer_preserves_native_identity_authentication_folder_and_both_transports()
    {
        // Arrange
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = limit.Token;
        var deployment = await fixture.Get(ct);
        var runtime = deployment.Runtime;
        var directory = Path.Join(deployment.Root, "retained-writer");
        var site = InventoryYamlReader.Read(await File.ReadAllTextAsync(Path.Join(directory, "site.yaml"), ct)).ShouldBeSuccess();
        var retained = (RetainedSyncthingService)site.Services.ShouldHaveSingleItem();
        var custody = JsonNode.Parse(await File.ReadAllTextAsync(Path.Join(directory, "custody.json"), ct))!.AsObject();
        var originalContainer = custody["container"]!.GetValue<string>();
        var password = custody["password"]!.GetValue<string>();
        var container = originalContainer;
        var gui = retained.Gui.Port;
        var transfer = retained.SyncPort;
        var xml = await File.ReadAllTextAsync(Path.Join(directory, "review.xml"), ct);

        // Act
        var verified = await RetainedSyncthingConfiguration.Verify(directory, retained, ct);

        // Assert
        verified.ShouldBeSuccess();
        var publishedDirectory = Path.Join(directory, "published");
        var compose = await File.ReadAllTextAsync(Path.Join(publishedDirectory, "docker-compose.yaml"), ct);
        InventoryComposeInspector.Images(site, "retained", compose).ShouldBeSuccess();
        var privateGui = XElement.Parse(xml).Element("gui")!;
        foreach (var fileName in Directory.EnumerateFiles(publishedDirectory, "*", SearchOption.AllDirectories))
        {
            var artifact = await File.ReadAllTextAsync(fileName, ct);
            artifact.Contains(privateGui.Element("apikey")!.Value, StringComparison.Ordinal).ShouldBeFalse();
            artifact.Contains(privateGui.Element("password")!.Value, StringComparison.Ordinal).ShouldBeFalse();
            artifact.Contains(password, StringComparison.Ordinal).ShouldBeFalse();
        }
        using var client = new HttpClient();
        client.BaseAddress = new Uri($"http://127.0.0.1:{gui}/");
        using var api = new HttpClient();
        api.BaseAddress = client.BaseAddress;
        api.DefaultRequestHeaders.Add("X-API-Key", privateGui.Element("apikey")!.Value);
        for (var generation = 0; generation < 2; generation++)
        {
            if (generation == 1)
            {
                container = await runtime.Replace("retained", publishedDirectory, new Dictionary<string, string>(), ct, retained: true);
                container.ShouldNotBe(originalContainer);
            }

            foreach (var (socket, port) in new[] { ("8384/tcp", gui), ("22000/tcp", transfer), ("22000/udp", transfer) })
            {
                var binding = await runtime.Execute(["port", container, socket], null, ct);
                binding.ExitCode.ShouldBe(0, $"Expected a host binding for {socket} on generation {generation}.");
                binding.StandardOutput.Trim().ShouldBe("127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture));
            }

            await SyncthingObservation.Eventually(async () => await RetainedSyncthingFixture.Healthy(client, ct), ct);
            using var bad = await client.PostAsJsonAsync(new Uri("rest/noauth/auth/password", UriKind.Relative), new { username = "custodian", password = "wrong" }, ct);
            bad.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            using var login = await client.PostAsJsonAsync(new Uri("rest/noauth/auth/password", UriKind.Relative), new { username = "custodian", password }, ct);
            login.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            using var stream = new TcpClient();
            await stream.ConnectAsync(IPAddress.Loopback, transfer, ct);
            var system = await api.GetStringAsync(new Uri("rest/system/status", UriKind.Relative), ct);
            JsonNode.Parse(system)!["myID"]!.GetValue<string>().ShouldBe(retained.DeviceId);
            var folder = JsonNode.Parse(await api.GetStringAsync(new Uri("rest/config/folders/collected", UriKind.Relative), ct))!;
            folder["type"]!.GetValue<string>().ShouldBe("receiveonly");
            folder["versioning"]!["type"]!.GetValue<string>().ShouldBe("simple");
            var file = await runtime.Run(["exec", container, "sha256sum", "/synchronized/incoming/kept"], null, ct);
            file[..64].ShouldBe(custody["file"]!.GetValue<string>());
            await SyncthingObservation.Eventually(async () =>
            {
                var delivered = await runtime.Execute(["exec", container, "cat", "/synchronized/incoming/quic-transfer"], null, ct);
                return delivered.ExitCode == 0 && delivered.StandardOutput == "sent only over the published QUIC endpoint";
            }, ct);
            await runtime.Run(["exec", container, "/bin/sh", "-ec", "grep -ih ':55F0 ' /proc/net/udp /proc/net/udp6 | grep -q ."], null, ct);
        }

        var after = await runtime.Run(["exec", container, "/bin/sh", "-ec", "cd /var/syncthing/config; sha256sum config.xml cert.pem key.pem"], null, ct);
        after.ShouldBe(custody["original"]!.GetValue<string>());
    }
}
