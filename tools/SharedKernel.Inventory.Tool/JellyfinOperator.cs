using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declaration completely, then each credential, and only then sends the first request.</summary>
internal sealed class JellyfinOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private static readonly TimeSpan Deadline = TimeSpan.FromMinutes(5);

    /// <summary>Runs one verb and returns 1 when the server does not match, and 2 when the declaration is invalid or a credential is missing or refused.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="verb"><c>plan</c>, <c>apply</c> or <c>verify</c>.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="ct">Cancels the command.</param>
    internal async Task<int> Run(InvocationConfiguration io, string verb, string path, CancellationToken ct)
    {
        JellyfinSite site;
        try
        {
            site = await JellyfinSiteReader.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message("Jellyfin site declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var secrets = Secrets(site, out var missing);
        if (missing is not null)
        {
            await io.Error.WriteLineAsync($"The environment variable {missing} is not set; nothing was sent.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return await Reconcile(io, verb, site, secrets, ct).ConfigureAwait(false);
    }

    private async Task<int> Reconcile(InvocationConfiguration io, string verb, JellyfinSite site, Dictionary<string, string> secrets, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(Deadline);
            using var handler = (openTransport ?? OperatorHttp.Handler)();
            using var http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(60) };
            return await new JellyfinReconciliation(new JellyfinApi(http, site.Origin, site.DeviceId), site, secrets).Execute(io.Output, verb, timeout.Token).ConfigureAwait(false);
        }
        catch (JellyfinRefusal refusal)
        {
            await io.Error.WriteLineAsync(refusal.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (Exception ex) when (ex is InvalidDataException or ReadbackMismatchException)
        {
            await io.Error.WriteLineAsync(("Jellyfin did not confirm the declared state: " + ex.Message).AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ex is ReadbackMismatchException ? ToolExitCodes.Failed : ToolExitCodes.NoResult;
        }
        catch (HttpRequestException ex)
        {
            await io.Error.WriteLineAsync($"Jellyfin did not answer as expected (status {(ex.StatusCode is { } status ? (int)status : 0)}); stopped without further changes.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            await io.Error.WriteLineAsync("Jellyfin did not confirm the declared state.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }

    private Dictionary<string, string> Secrets(JellyfinSite site, out string? missing)
    {
        var read = readSecret ?? SiteCustody.Read;
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        missing = null;
        foreach (var reference in site.References.Concat(site.Administrator.PreviousPasswordRef is { } previous ? [previous] : []))
        {
            var value = read(reference);
            if (!string.IsNullOrEmpty(value))
            {
                found[reference] = value;
            }
            else if (reference != site.Administrator.PreviousPasswordRef)
            {
                missing ??= reference;
            }
        }

        return found;
    }
}
