using System.CommandLine;
using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Asserts that a restored ntfy auth database still authenticates the declared devices: every device that the declaration says reads the topic on the server is present, not tombstoned,
/// has a surviving password hash and holds a read grant on the topic. It never writes and prints only declared names. Exit codes: 0 proven, 1 not restored as declared, 2 the declaration was refused or names no device for the topic.
/// </summary>
internal static class NtfyRestoreOperator
{
    /// <summary>Verifies one restored database.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="site">The declaration path.</param>
    /// <param name="database">The restored <c>auth.db</c>.</param>
    /// <param name="server">The declared server whose devices are expected.</param>
    /// <param name="topic">The topic that each expected device must read.</param>
    /// <param name="ct">Cancels the run.</param>
    internal static async Task<int> Verify(InvocationConfiguration io, string site, string database, string server, string topic, CancellationToken ct)
    {
        NtfyDeviceSite declared;
        try
        {
            declared = await NtfyDeviceSite.Read(site, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message("ntfy declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var devices = declared.Devices.Where(device => device.Reads.Any(read => read.Server == server && read.Topic == topic)).Select(static device => device.Name).ToArray();
        if (devices.Length == 0)
        {
            await io.Error.WriteLineAsync($"REFUSED no declared device reads topic {topic} on server {server}: the drill would assert nothing about the device set and would pass on an empty database".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var read = NtfyAuthDatabase.Read(database);
        var failures = read.Snapshot is { } snapshot ? NtfyRestoreChecker.Failures(snapshot, devices, topic) : [$"the restored database: {read.Failure}"];
        var report = new SmokeReport(io, ct);
        foreach (var failure in failures)
        {
            await report.Add(SmokeVerdict.Fail(failure)).ConfigureAwait(false);
        }

        if (report.Failed)
        {
            return report.ExitCode;
        }

        var count = devices.Length.ToString(CultureInfo.InvariantCulture);
        await report.Add(SmokeVerdict.Pass($"{count} device user(s) restored with a read grant on {topic}: {string.Join(", ", devices)} ({read.Snapshot!.Users.Count.ToString(CultureInfo.InvariantCulture)} user(s) in the database)")).ConfigureAwait(false);
        return report.ExitCode;
    }
}
