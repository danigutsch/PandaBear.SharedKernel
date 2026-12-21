using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks each process's actual mounts, native socket and membership independently of the approved Compose file.</summary>
public sealed class PaperlessRuntimeTests
{
    [Theory]
    [InlineData("archive", "valid", true)]
    [InlineData("archive-db", "valid", true)]
    [InlineData("archive-broker", "valid", true)]
    [InlineData("archive", "writable-marker", false)]
    [InlineData("archive", "foreign-media", false)]
    [InlineData("archive", "missing-socket", false)]
    [InlineData("archive-broker", "foreign-queue", false)]
    [InlineData("archive-db", "published-private", false)]
    [InlineData("archive-other", "valid", false)]
    public async Task Native_roles_own_their_exact_storage_and_only_the_application_listens_on_the_host(string member, string scenario, bool valid)
    {
        // Act
        var loaded = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);

        // Assert
        var site = loaded.ShouldBeSuccess();
        var archive = site.Services.OfType<PaperlessService>().ShouldHaveSingleItem();
        var host = site.Hosts[0] with { Management = new(new("lan", 22, "owner", "pins", "KEY_FILE"), "filing", "/srv/stage", "/srv/state") };
        (string Target, string Source, bool Writable)[] paths = member switch
        {
            "archive" =>
            [
                ("/run/paperless-library", archive.Library.Root + "/.paperless-library", scenario == "writable-marker"),
                ("/usr/src/paperless/data", archive.StorageRoot + "/data", true),
                ("/usr/src/paperless/media", scenario == "foreign-media" ? "/foreign" : archive.Library.Root + "/media", true),
                ("/usr/src/paperless/consume", archive.Library.Root + "/consume", true),
                ("/usr/src/paperless/export", archive.Library.Root + "/export", true),
            ],
            "archive-db" => [("/var/lib/postgresql/data", archive.StorageRoot + "/postgres", true)],
            _ => [("/data", scenario == "foreign-queue" ? "/foreign" : archive.StorageRoot + "/redis", true)],
        };
        var binds = JsonSerializer.Serialize(paths.Select(p => new { Type = "bind", Source = p.Source, Destination = p.Target, RW = p.Writable }));
        var ports = (member == "archive" && scenario != "missing-socket") || scenario == "published-private"
            ? """{"8000/tcp":[{"HostIp":"192.0.2.86","HostPort":"9420"}]}""" : "{}";
        var observer = ScriptedProcessRunner.Answering(_ => new(0, binds + "\n" + ports + "\n{\"filing_aspire\":{}}"));

        var matches = await ServiceRuntime.Matches(observer, host, DeployedService.From(archive), member, "native-container", TestContext.Current.CancellationToken);

        matches.ShouldBe(valid);
    }
}
