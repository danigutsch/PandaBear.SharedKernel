using System.Diagnostics;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Stands in for owned processes that outlive an isolated run or call its private engine late.</summary>
internal static class IsolatedPodmanLateCallers
{
    /// <summary>Gets the environment an owned process inherits from the isolated child.</summary>
    /// <param name="child">The child the wrapper started.</param>
    /// <returns>Environment entries that include the child's private engine configuration.</returns>
    internal static string[] OwnedEnvironment(ProcessStartInfo child) =>
        ["PATH=/usr/bin", "CONTAINERS_CONF=" + child.Environment["CONTAINERS_CONF"]];

    /// <summary>
    /// Waits until the private root is removed and then recreates Podman's alive marker in it, as a late call to the private engine
    /// does after a runtime refresh, such as a container inspection.
    /// </summary>
    /// <param name="alive">The marker path below the private root.</param>
    /// <param name="ct">Stops the wait.</param>
    /// <returns>A task that completes once the marker was recreated.</returns>
    internal static async Task RecreateAfterRemoval(string alive, CancellationToken ct)
    {
        var root = Path.GetDirectoryName(Path.GetDirectoryName(alive))!;
        while (Directory.Exists(root))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1), ct);
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(alive)!);
        await File.WriteAllTextAsync(alive, string.Empty, ct);
    }
}
