using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost.Tests;

/// <summary>Checks that persistent storage stays intact when native certificate and key validation fails.</summary>
public sealed class SyncthingIdentityTests
{
    [Fact]
    public async Task Foreign_certificate_or_mismatched_key_is_refused_before_opening_the_native_database()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        var ct = limit.Token;
        await using var runtime = new SyncthingRuntime();
        await runtime.Prepare(ct);
        var expected = await SyntheticSyncIdentity.Generate(runtime, ct);
        var foreign = await SyntheticSyncIdentity.Generate(runtime, ct);
        var storage = await runtime.Storage("retained", ct);
        string[] run = ["run", "--rm", "--network=none", "--user", "1000:1000", "--volume", storage + ":/var/syncthing", "--entrypoint", "/bin/sh"];
        await runtime.Run([.. run, SyncthingComposeProfile.Image, "-ec", "printf original > /var/syncthing/retained"], null, ct);

        var wrong = new Dictionary<string, string>(foreign.Parameters("SITE")) { ["SITE_CONFIGURATION"] = "<configuration/>" };
        string[] start = [.. run, "--env", "SITE_CERT", "--env", "SITE_KEY", "--env", "SITE_CONFIGURATION", SyncthingComposeProfile.Image,
            .. SyncthingComposeProfile.Arguments(expected.DeviceId, compose: false)];
        var unpinned = await runtime.Execute(start, wrong, ct);
        unpinned.ExitCode.ShouldBe(65);
        wrong["SITE_CERT"] = expected.Parameters("SITE")["SITE_CERT"];
        var mismatched = await runtime.Execute(start, wrong, ct);
        mismatched.ExitCode.ShouldBe(65);

        var retained = await runtime.Run([.. run, SyncthingComposeProfile.Image, "-ec",
            "[ ! -e /var/syncthing/state ] && [ ! -e /var/syncthing/files ] && cat /var/syncthing/retained"], null, ct);
        retained.ShouldBe("original");
    }
}
