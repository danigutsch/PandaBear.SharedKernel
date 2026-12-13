using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads one declaration and runs one family of its checks. Nothing is sent before the whole declaration is valid, every check is a read, no check is
/// retried, and a check that cannot run is unproven, never a pass. Exit codes: 0 all proven, 1 a failure, 2 an unproven check, an invalid declaration or the census file
/// could not be read.
/// </summary>
internal sealed class EndpointsOperator(Func<HttpMessageHandler>? openTransport = null, TimeProvider? time = null)
{
    /// <summary>Runs <paramref name="kind"/>: <c>certificates</c>, <c>listeners</c> or <c>links</c>.</summary>
    internal async Task<int> Run(InvocationConfiguration io, string kind, string path, double seconds, CancellationToken ct)
    {
        EndpointsSite site;
        try
        {
            site = await EndpointsSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message("endpoints declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var report = new SmokeReport(io, ct);
        var deadline = TimeSpan.FromSeconds(seconds);
        try
        {
            switch (kind)
            {
                case "certificates" when site.Certificates is { } certificates:
                    using (var trust = EndpointTrust.Open(certificates.Trust is null ? null : await EndpointFiles.Read(site.Directory, certificates.Trust, ct).ConfigureAwait(false)))
                    {
                        await new EndpointCertificateCheck(certificates, site.Directory, trust, deadline, time ?? TimeProvider.System, report).Run(ct).ConfigureAwait(false);
                    }

                    break;
                case "listeners" when site.Listeners is { } listeners:
                    return await Listeners(io, site, listeners, deadline, report, ct).ConfigureAwait(false);
                case "links" when site.Links is { } links:
                    await Links(site, links, seconds, report, ct).ConfigureAwait(false);
                    break;
                default:
                    await io.Error.WriteLineAsync($"The declaration has no {kind} section, so nothing is proven.".AsMemory(), ct).ConfigureAwait(false);
                    return ToolExitCodes.NoResult;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            await io.Error.WriteLineAsync($"Invalid endpoints declaration input: {ex.Message}".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return report.ExitCode;
    }

    private static async Task<int> Listeners(InvocationConfiguration io, EndpointsSite site, EndpointListenerSection section, TimeSpan deadline, SmokeReport report, CancellationToken ct)
    {
        IReadOnlySet<ListenerSocket>? census = null;
        if (section.Census is { } declared)
        {
            try
            {
                census = ListenerCensusParser.Parse(await EndpointFiles.ReadText(site.Directory, declared.File, ct).ConfigureAwait(false), declared.Format);
            }
            catch (IOException ex)
            {
                await io.Error.WriteLineAsync($"UNPROVEN {section.Address}: could not read the listener census: {ex.Message}".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }
        }

        await new EndpointListenerCheck(section, deadline, report).Run(census, ct).ConfigureAwait(false);
        return report.ExitCode;
    }

    private async Task Links(EndpointsSite site, EndpointLinkSection section, double seconds, SmokeReport report, CancellationToken ct)
    {
        using var trust = EndpointTrust.Open(section.Trust is null ? null : await EndpointFiles.Read(site.Directory, section.Trust, ct).ConfigureAwait(false));
        using var handler = (openTransport ?? (() => EndpointLinkTransport.Open(trust, section.Trust is not null, section.Pins)))();
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        await new EndpointLinkCheck(section, new SmokeClient(http, TimeSpan.FromSeconds(seconds), "inventory-endpoints-links"), report).Run(ct).ConfigureAwait(false);
    }
}
