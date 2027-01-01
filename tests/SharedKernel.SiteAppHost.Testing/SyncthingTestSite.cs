using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Renders independent site projects with the same operator-facing publisher.</summary>
internal static class SyncthingTestSite
{
    /// <summary>Creates a site from independent identities and persistent engine storage.</summary>
    public static async Task<string> Site(SyncthingRuntime runtime, SyntheticSyncIdentity amber, SyntheticSyncIdentity indigo, CancellationToken ct)
    {
        var sample = await BoundedReader.ReadAllText(Path.Join(AppContext.BaseDirectory, "Sites", "syncthing.yaml"), BoundedReader.TextFileLimit, ct);
        using var portA = new TcpListener(IPAddress.Loopback, 0);
        using var portB = new TcpListener(IPAddress.Loopback, 0);
        portA.Start();
        portB.Start();
        return sample.Replace("SSV7NJ7-IYAN5K5-H4N4YPA-G6ZDXLK-EVCXV5A-KO7JZV6-DC3BFMQ-KQOH3AR", amber.DeviceId, StringComparison.Ordinal)
            .Replace("2C6GTTU-OERDITB-PWNX5Y6-7MWXYKS-MZW35FC-6IQL5JW-6Y4AK35-QNH2GAV", indigo.DeviceId, StringComparison.Ordinal)
            .Replace("tcp://198.51.100.59:22159", "tcp://indigo-sync:22000", StringComparison.Ordinal)
            .Replace("tcp://192.0.2.41:22141", "tcp://amber-sync:22000", StringComparison.Ordinal)
            .Replace("192.0.2.41", "127.0.0.1", StringComparison.Ordinal).Replace("198.51.100.59", "127.0.0.2", StringComparison.Ordinal)
            .Replace("syncPort: 22141", "syncPort: " + ((IPEndPoint)portA.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("syncPort: 22159", "syncPort: " + ((IPEndPoint)portB.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("/srv/amber/synchronization", await runtime.Storage("amber", ct), StringComparison.Ordinal)
            .Replace("/srv/indigo/synchronization", await runtime.Storage("indigo", ct), StringComparison.Ordinal);
    }

    /// <summary>Publishes a real native Compose project through the Aspire AppHost.</summary>
    /// <exception cref="InvalidOperationException">The AppHost failed to publish the synthetic site.</exception>
    public static async Task Publish(string directory, string yaml, string host, CancellationToken ct, string? sourceDirectory = null)
    {
        Directory.CreateDirectory(directory);
        var site = Path.Join(sourceDirectory ?? directory, "site.yaml");
        await File.WriteAllTextAsync(site, yaml, ct);
        string[] publish = ["--site", site, "--site-host", host, "--operation", "publish", "--step", "publish", "--output-path", directory];
        if (Environment.GetEnvironmentVariable("SITE_TEST_PACKED_APPHOST") is { Length: > 0 } packed)
        {
            var executable = new PathExecutableResolver(Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows()).Resolve("dotnet");
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(Path.GetFullPath(packed));
            foreach (var argument in publish)
            {
                start.ArgumentList.Add(argument);
            }

            var result = await new SystemProcessRunner().Run(start, null, ct);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException("The installed AppHost failed to publish the synthetic site.");
            }

            return;
        }

        var exit = await AppHost.Run(publish);
        if (exit != 0)
        {
            throw new InvalidOperationException("The AppHost failed to publish the synthetic site.");
        }
    }
}
