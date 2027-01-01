using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Holds native synthetic identity material in memory for exactly one disposable peer.</summary>
internal sealed class SyntheticSyncIdentity
{
    private SyntheticSyncIdentity(string id, string certificate, string key) => (DeviceId, Certificate, Key) = (id, certificate, key);

    /// <summary>Gets the independently generated native certificate ID.</summary>
    public string DeviceId { get; }
    private string Certificate { get; }
    private string Key { get; }

    /// <summary>Generates an independent identity inside the reviewed native image.</summary>
    /// <exception cref="InvalidOperationException">The native generator returned no device ID, certificate or key.</exception>
    public static async Task<SyntheticSyncIdentity> Generate(SyncthingRuntime runtime, CancellationToken ct)
    {
        const string generate = """
            syncthing generate --home=/tmp/test-identity > /dev/null 2>&1
            syncthing device-id --home=/tmp/test-identity
            base64 -w0 /tmp/test-identity/cert.pem
            printf '\n'
            base64 -w0 /tmp/test-identity/key.pem
            """;
        var output = await runtime.Run(["run", "--rm", "--network=none", "--entrypoint", "/bin/sh", SyncthingComposeProfile.Image,
            "-eu", "-c", generate], null, ct);
        var lines = output.Trim().Split('\n', StringSplitOptions.TrimEntries);
        if (lines.Length != 3)
        {
            throw new InvalidOperationException("The native identity generator did not return a device ID, certificate and key.");
        }

        return new SyntheticSyncIdentity(lines[0], lines[1], lines[2]);
    }

    /// <summary>Supplies the published service's base64 PEM parameters solely to its native process.</summary>
    public IReadOnlyDictionary<string, string> Parameters(string service) =>
        new Dictionary<string, string> { [service + "_CERT"] = Certificate, [service + "_KEY"] = Key };
}
