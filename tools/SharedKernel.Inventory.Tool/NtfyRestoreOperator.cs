using System.CommandLine;
using System.Globalization;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Asserts that a restored ntfy auth database still authenticates the declared devices: every device that the declaration says reads the topic on the server is present, not tombstoned,
/// has a surviving password hash and holds a read grant on the topic. It never writes and prints only declared names. Exit codes: 0 proven, 1 anything else.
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid ntfy declaration: " + ex.Message : "Invalid ntfy declaration.").AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var devices = declared.Devices.Where(device => device.Reads.Any(read => read.Server == server && read.Topic == topic)).Select(static device => device.Name).ToArray();
        if (devices.Length == 0)
        {
            await io.Error.WriteLineAsync($"FAIL no declared device reads topic {topic} on server {server}: the drill would assert nothing about the device set and would pass on an empty database".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var read = NtfyAuthDatabase.Read(database);
        var failures = read.Snapshot is { } snapshot ? NtfyRestoreChecker.Failures(snapshot, devices, topic) : [$"the restored database: {read.Failure}"];
        foreach (var failure in failures)
        {
            await io.Error.WriteLineAsync($"FAIL {failure}".AsMemory(), ct).ConfigureAwait(false);
        }

        if (failures.Count > 0)
        {
            return 1;
        }

        var count = devices.Length.ToString(CultureInfo.InvariantCulture);
        await io.Output.WriteLineAsync($"OK {count} device user(s) restored with a read grant on {topic}: {string.Join(", ", devices)} ({read.Snapshot!.Users.Count.ToString(CultureInfo.InvariantCulture)} user(s) in the database)".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }
}
