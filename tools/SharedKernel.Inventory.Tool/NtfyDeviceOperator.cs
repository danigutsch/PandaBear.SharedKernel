using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declaration completely, then each credential, then proves each device, the drill reader and anonymous refusal with GET requests only.</summary>
internal sealed class NtfyDeviceOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Runs <c>verify</c> and returns the highest exit code of the verdicts on the devices, the drill reader and anonymous refusal.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="seconds">The deadline of each request in seconds.</param>
    /// <param name="ct">Cancels the command.</param>
    public async Task<int> Verify(InvocationConfiguration io, string path, double seconds, CancellationToken ct)
    {
        var site = await ReadSite(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return ToolExitCodes.NoResult;
        }

        using var handler = (openTransport ?? OperatorHttp.Handler)();
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        var probe = new NtfyProbe(new NtfyApi(http, TimeSpan.FromSeconds(seconds)), site.Servers);
        var read = readSecret ?? SiteCustody.Read;
        var report = new SmokeReport(io, ct);
        foreach (var device in site.Devices)
        {
            await Device(report, probe, device, read(device.PasswordReference), ct).ConfigureAwait(false);
        }

        if (site.Drill is { } drill)
        {
            await report.Add(await Drill(probe, drill, read(drill.PasswordReference), ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        foreach (var (server, topic) in Topics(site))
        {
            await report.Add(await probe.Anonymous(server, topic, ct).ConfigureAwait(false) ?? SmokeVerdict.Pass($"anonymous @ {server}: refused on {topic}")).ConfigureAwait(false);
        }

        return report.ExitCode;
    }

    private static async Task Device(SmokeReport report, NtfyProbe probe, NtfyDevice device, string? password, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(password))
        {
            await report.Add(SmokeVerdict.Unproven($"{device.Name}: the password variable {device.PasswordReference} is not set, so the device cannot be proven")).ConfigureAwait(false);
            return;
        }

        var findings = new List<SmokeVerdict>();
        foreach (var group in device.Reads.GroupBy(static read => read.Server))
        {
            // WHY: A credential that fails /v1/account fails every read for the same reason, and each extra failed authentication spends the
            // server's rate limit: enough of them and ntfy answers 429 to the rest of the run, turning one finding into noise.
            if (await probe.Identity(group.Key, device.Name, password, ct).ConfigureAwait(false) is { } stranger)
            {
                findings.Add(stranger);
                continue;
            }

            foreach (var read in group)
            {
                if (await probe.Read(group.Key, device.Name, password, read.Topic, ct).ConfigureAwait(false) is { } refused)
                {
                    findings.Add(refused);
                }
            }
        }

        if (findings.Count == 0)
        {
            var servers = string.Join(", ", device.Reads.Select(static read => read.Server).Distinct());
            findings.Add(SmokeVerdict.Pass($"{device.Name} @ {servers}: own user, reads {string.Join(", ", device.Reads.Select(static read => $"{read.Server}/{read.Topic}"))}"));
        }

        foreach (var finding in findings)
        {
            await report.Add(finding).ConfigureAwait(false);
        }
    }

    private static async Task<SmokeVerdict> Drill(NtfyProbe probe, NtfyDrill drill, string? password, CancellationToken ct)
        => string.IsNullOrEmpty(password)
            ? SmokeVerdict.Unproven($"{drill.User}: the password variable {drill.PasswordReference} is not set, so the drill reader cannot be proven")
            : await probe.Read(drill.Server, drill.User, password, drill.Topic, ct).ConfigureAwait(false)
                ?? SmokeVerdict.Pass($"{drill.User} @ {drill.Server} (drill reader): reads {drill.Topic}");

    private static IEnumerable<(string Server, string Topic)> Topics(NtfyDeviceSite site)
        => site.Devices.SelectMany(static device => device.Reads.Select(static read => (read.Server, read.Topic)))
            .Concat(site.Drill is { } drill ? [(drill.Server, drill.Topic)] : []).Distinct();

    private static async Task<NtfyDeviceSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await NtfyDeviceSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message("ntfy site declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
