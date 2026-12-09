using System.CommandLine;
using System.Runtime.CompilerServices;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declaration completely, then each credential, then proves each device, the drill reader and anonymous refusal with GET requests only.</summary>
internal sealed class NtfyDeviceOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Runs <c>verify</c> and returns 1 when any device, the drill reader or anonymous refusal is not proven.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="seconds">The deadline of each request in seconds.</param>
    /// <param name="ct">Cancels the command.</param>
    internal async Task<int> Verify(InvocationConfiguration io, string path, double seconds, CancellationToken ct)
    {
        var site = await ReadSite(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return 1;
        }

        using var handler = (openTransport ?? DnsRecordOperator.Transport)();
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        var probe = new NtfyProbe(new NtfyApi(http, TimeSpan.FromSeconds(seconds)), site.Servers);
        var failed = false;
        await foreach (var outcome in Outcomes(site, probe, readSecret ?? Environment.GetEnvironmentVariable, ct).ConfigureAwait(false))
        {
            failed |= await Report(io, outcome, ct).ConfigureAwait(false);
        }

        return failed ? 1 : 0;
    }

    private static async IAsyncEnumerable<NtfyOutcome> Outcomes(NtfyDeviceSite site, NtfyProbe probe, Func<string, string?> read, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var device in site.Devices)
        {
            yield return await Device(probe, device, read(device.PasswordReference), ct).ConfigureAwait(false);
        }

        if (site.Drill is { } drill)
        {
            yield return await Drill(probe, drill, read(drill.PasswordReference), ct).ConfigureAwait(false);
        }

        foreach (var (server, topic) in Topics(site))
        {
            yield return new($"anonymous @ {server}", $"refused on {topic}", await probe.Anonymous(server, topic, ct).ConfigureAwait(false));
        }
    }

    private static async Task<NtfyOutcome> Device(NtfyProbe probe, NtfyDevice device, string? password, CancellationToken ct)
    {
        var servers = string.Join(", ", device.Reads.Select(static read => read.Server).Distinct());
        var subject = $"{device.Name} @ {servers}";
        if (string.IsNullOrEmpty(password))
        {
            return new(subject, string.Empty, [$"{device.Name}: the password variable {device.PasswordReference} is not set, so the device cannot be proven"]);
        }

        var findings = new List<string>();
        foreach (var group in device.Reads.GroupBy(static read => read.Server))
        {
            // A credential that fails /v1/account fails every read for the same reason, and each extra failed authentication spends the
            // server's rate limit: enough of them and ntfy answers 429 to the rest of the run, turning one finding into noise.
            var identity = await probe.Identity(group.Key, device.Name, password, ct).ConfigureAwait(false);
            findings.AddRange(identity);
            foreach (var read in identity.Count == 0 ? group.AsEnumerable() : [])
            {
                findings.AddRange(await probe.Read(group.Key, device.Name, password, read.Topic, ct).ConfigureAwait(false));
            }
        }

        return new(subject, $"own user, reads {string.Join(", ", device.Reads.Select(static read => $"{read.Server}/{read.Topic}"))}", findings);
    }

    private static async Task<NtfyOutcome> Drill(NtfyProbe probe, NtfyDrill drill, string? password, CancellationToken ct)
    {
        var subject = $"{drill.User} @ {drill.Server} (drill reader)";
        return string.IsNullOrEmpty(password)
            ? new(subject, string.Empty, [$"{drill.User}: the password variable {drill.PasswordReference} is not set, so the drill reader cannot be proven"])
            : new(subject, $"reads {drill.Topic}", await probe.Read(drill.Server, drill.User, password, drill.Topic, ct).ConfigureAwait(false));
    }

    private static IEnumerable<(string Server, string Topic)> Topics(NtfyDeviceSite site)
        => site.Devices.SelectMany(static device => device.Reads.Select(static read => (read.Server, read.Topic)))
            .Concat(site.Drill is { } drill ? [(drill.Server, drill.Topic)] : []).Distinct();

    private static async Task<bool> Report(InvocationConfiguration io, NtfyOutcome outcome, CancellationToken ct)
    {
        if (outcome.Findings.Count == 0)
        {
            await io.Output.WriteLineAsync($"OK {outcome.Subject}: {outcome.Success}".AsMemory(), ct).ConfigureAwait(false);
            return false;
        }

        foreach (var finding in outcome.Findings)
        {
            await io.Error.WriteLineAsync($"FAIL {finding}".AsMemory(), ct).ConfigureAwait(false);
        }

        return true;
    }

    private static async Task<NtfyDeviceSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await NtfyDeviceSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid ntfy site declaration: " + ex.Message : "Invalid ntfy site declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
