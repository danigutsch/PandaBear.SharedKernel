using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Reads native peer state and independent file contents.</summary>
internal static class SyncthingObservation
{
    /// <summary>Waits for the running native API to identify this device.</summary>
    internal static async Task Ready(SyncthingRuntime runtime, string container, string expected, CancellationToken ct) => await Eventually(async () =>
    {
        var status = await runtime.Execute(["exec", container, "syncthing", "cli", "--home=/dev/shm/site-syncthing", "show", "system"], null, ct);
        return status.ExitCode == 0 && (string?)JsonNode.Parse(status.StandardOutput)?["myID"] == expected;
    }, ct);

    /// <summary>Writes distinctive content through the local native peer.</summary>
    internal static async Task<string> Write(SyncthingRuntime runtime, string container, string path, string content, CancellationToken ct) =>
        await runtime.Run(["exec", container, "/bin/sh", "-ec", "printf '%s' \"$2\" > \"/var/syncthing/files/$1\"", "write", path, content], null, ct);

    /// <summary>Reads a file digest independently of the synchronization API.</summary>
    internal static async Task<string?> Digest(SyncthingRuntime runtime, string container, string path, CancellationToken ct)
    {
        var value = await runtime.Execute(["exec", container, "sha256sum", "/var/syncthing/files/" + path], null, ct);
        return value.ExitCode == 0 ? value.StandardOutput.Split(' ')[0] : null;
    }

    /// <summary>Waits for the independently hashed file to match the supplied content.</summary>
    internal static async Task Matches(SyncthingRuntime runtime, string container, string path, string value, CancellationToken ct)
    {
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        await Eventually(async () => await Digest(runtime, container, path, ct) == expected, ct);
    }

    /// <summary>Waits for a bounded native observation.</summary>
    internal static async Task Eventually(Func<Task<bool>> condition, CancellationToken ct)
    {
        while (!await condition())
        {
            await Task.Delay(TimeSpan.FromSeconds(1), TimeProvider.System, ct);
        }
    }
}
