using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks native ID, file size and SHA independently of the web login page.</summary>
public sealed class PaperlessGuestReadbackTests
{
    [Theory]
    [InlineData("401", "correct", true)]
    [InlineData("403", "correct", true)]
    [InlineData("200", "correct", false)]
    [InlineData("404", "correct", false)]
    [InlineData("failed", "correct", false)]
    [InlineData("401", "altered", false)]
    [InlineData("403", "missing", false)]
    public async Task Only_a_protected_socket_and_the_declared_native_original_satisfy_readback(string status, string original, bool expected)
    {
        // Act
        var loaded = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);

        // Assert
        var site = loaded.ShouldBeSuccess();
        var archive = site.Services.OfType<PaperlessService>().ShouldHaveSingleItem();
        var nativeReads = 0;
        var observer = ScriptedProcessRunner.Answering(run =>
        {
            if (run.FileName == "/usr/bin/curl")
            {
                run.Arguments.ShouldContain("http://192.0.2.86:9420/api/documents/1/download/?original=true");
                run.Arguments.ShouldContain("Host: archive.example.test");
                return new ProcessOutput(status == "failed" ? 1 : 0, status);
            }

            nativeReads++;
            run.FileName.ShouldBe("/usr/bin/docker");
            run.Arguments.Take(4).ToArray().ShouldBe(["exec", "--user", "paperless", "web-container"]);
            run.Arguments.TakeLast(2).ToArray().ShouldBe(["1", "68"]);
            return new ProcessOutput(original == "missing" ? 1 : 0, original == "altered" ? new string('a', 64) : archive.Library.Readback.OriginalSha256);
        });

        var result = await DeployedService.From(archive).Unready(observer, site.Hosts[0], archive.Id, "web-container", TestContext.Current.CancellationToken);
        result.ShouldBe(expected ? null : "restore protected document original for archive");
        nativeReads.ShouldBe(status is "401" or "403" ? 1 : 0);
        var dependency = await DeployedService.From(archive).Unready(observer, site.Hosts[0], archive.Id + "-db", "database", TestContext.Current.CancellationToken);
        dependency.ShouldBeNull();
    }
}
