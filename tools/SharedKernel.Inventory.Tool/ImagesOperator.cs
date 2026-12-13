using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads one declaration and runs one image check. Nothing is read from a file or sent to a registry before the whole declaration is valid, every registry request is a
/// read with its own deadline, and a check that cannot run is a failure, never a pass. Only <c>pins update</c> writes, and only the digest of a reference in a declared file.
/// Exit codes: 0 all proven, 1 a failure, 2 an unproven reference or an invalid declaration.
/// </summary>
internal sealed class ImagesOperator(Func<HttpMessageHandler>? openTransport = null)
{
    /// <summary>Runs the command.</summary>
    internal async Task<int> Run(InvocationConfiguration io, ImagesInvocation command, CancellationToken ct)
    {
        ImagesSite site;
        try
        {
            site = await ImagesSite.Read(command.Path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message("images declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var report = new SmokeReport(io, ct);
        if (!await Section(io, site, command.Action, ct).ConfigureAwait(false))
        {
            return ToolExitCodes.NoResult;
        }

        var asks = command.Action is ImagesAction.Published or ImagesAction.PinsUpdate || (command.Action == ImagesAction.PinsVerify && !command.Offline);
        using var handler = asks ? (openTransport ?? OperatorHttp.Handler)() : null;
        using var http = handler is null ? null : new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        var registry = http is null ? null : new RegistryClient(http, TimeSpan.FromSeconds(command.Seconds));
        switch (command.Action)
        {
            case ImagesAction.Parity:
                await new ImageParityCheck(site.Directory, site.Parity!, report).Run(ct).ConfigureAwait(false);
                break;
            case ImagesAction.Published:
                await new ImagePublishedCheck(site.Directory, site.Published!, registry!, report).Run(ct).ConfigureAwait(false);
                break;
            default:
                var files = await ImageSourceFiles.Read(site, site.Pins!, report, ct).ConfigureAwait(false);
                if (command.Action == ImagesAction.PinsUpdate)
                {
                    await new ImagePinsUpdater(site, site.Pins!, registry!, command.AdoptDrift, report).Run(files, ct).ConfigureAwait(false);
                }
                else
                {
                    await new ImagePinsVerifier(site.Pins!, registry, report).Run(files, ct).ConfigureAwait(false);
                }

                break;
        }

        return report.ExitCode;
    }

    private static async Task<bool> Section(InvocationConfiguration io, ImagesSite site, ImagesAction action, CancellationToken ct)
    {
        var (present, name) = action switch
        {
            ImagesAction.Parity => (site.Parity is not null, "parity"),
            ImagesAction.Published => (site.Published is not null, "published"),
            _ => (site.Pins is not null, "pins")
        };
        if (!present)
        {
            await io.Error.WriteLineAsync($"The declaration has no {name} section, so nothing is proven.".AsMemory(), ct).ConfigureAwait(false);
        }

        return present;
    }
}
