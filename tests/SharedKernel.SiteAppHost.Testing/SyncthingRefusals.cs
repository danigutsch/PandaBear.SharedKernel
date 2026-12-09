using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Starts two deliberately misconfigured native processes over one preexisting sentinel volume.</summary>
internal static class SyncthingRefusals
{
    /// <summary>Returns the two stopped container IDs for independent native observation.</summary>
    internal static async Task<(string Unpinned, string Mismatched)> Start(SyncthingRuntime runtime, SyntheticSyncIdentity expected,
        SyntheticSyncIdentity foreign, string storage, CancellationToken ct)
    {
        string[] options = ["--network=none", "--user", "1000:1000", "--volume", storage + ":/var/syncthing", "--entrypoint", "/bin/sh"];
        await runtime.Run(["run", "--rm", .. options, SyncthingComposeProfile.Image, "-ec", "printf original > /var/syncthing/retained"], null, ct);
        var environment = new Dictionary<string, string>(foreign.Parameters("SITE")) { ["SITE_CONFIGURATION"] = "<configuration/>" };
        string[] create = [.. options, "--env", "SITE_CERT", "--env", "SITE_KEY", "--env", "SITE_CONFIGURATION", SyncthingComposeProfile.Image,
            .. SyncthingComposeProfile.Arguments(expected.DeviceId, compose: false)];
        var unpinned = await runtime.Refusal(create, environment, ct);
        environment["SITE_CERT"] = expected.Parameters("SITE")["SITE_CERT"];
        return (unpinned, await runtime.Refusal(create, environment, ct));
    }
}
