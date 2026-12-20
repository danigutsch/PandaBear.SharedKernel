using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Integration;

/// <summary>Checks that persistent storage stays intact when native certificate and key validation fails.</summary>
public sealed class SyncthingIdentityTests(SyncthingFixture fixture)
{
    [Fact]
    public async Task Foreign_certificate_or_mismatched_key_is_refused_before_opening_the_native_database()
    {
        // Arrange
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = limit.Token;
        var deployment = await fixture.Get(ct);
        var runtime = deployment.Runtime;

        // Act
        foreach (var container in new[] { deployment.Unpinned, deployment.Mismatched })
        {
            var state = await runtime.Run(["inspect", "--format", "{{.State.Status}}:{{.State.ExitCode}}", container], null, ct);
            state.Trim().ShouldBe("exited:65");
            using var scratch = new TemporaryDirectory();
            await runtime.Run(["cp", container + ":/var/syncthing/.", scratch.Path], null, ct);
            Directory.GetFileSystemEntries(scratch.Path).Select(Path.GetFileName).ShouldBe(["retained"]);
            var content = await File.ReadAllTextAsync(Path.Join(scratch.Path, "retained"), ct);
            content.ShouldBe("original");
        }
    }
}
