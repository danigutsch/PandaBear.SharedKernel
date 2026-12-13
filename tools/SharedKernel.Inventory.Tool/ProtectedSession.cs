using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Runs one command against a protected service: reads the declaration completely, checks that it has what the command needs, reads the
/// declared token, opens one direct client, refuses a caller with more or less privilege than the command needs, and reports any native
/// failure as not confirmed.
/// </summary>
/// <typeparam name="TSite">The service's declaration.</typeparam>
/// <typeparam name="TApi">The service's client.</typeparam>
/// <param name="service">What the session needs to know of the service.</param>
/// <param name="openTransport">Opens the transport, or <see langword="null"/> for <see cref="OperatorHttp.Handler"/>.</param>
/// <param name="readSecret">Reads a credential by name, or <see langword="null"/> for <see cref="SiteCustody.Read"/>.</param>
internal sealed class ProtectedSession<TSite, TApi>(ProtectedService<TSite, TApi> service, Func<HttpMessageHandler>? openTransport, Func<string, string?>? readSecret)
    where TSite : class
{
    /// <summary>Reads a credential by name.</summary>
    internal Func<string, string?> Secrets => readSecret ?? SiteCustody.Read;

    /// <summary>Validates the declaration before reading the token or making any request, then runs one command.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="needs">Returns what the declaration lacks for the command, such as <c>has no protection section.</c>, or <see langword="null"/>.</param>
    /// <param name="access">Chooses the declared account and checks its privilege, or <see langword="null"/> for a session that sends no token.</param>
    /// <param name="run">Runs the command against the open client.</param>
    /// <param name="ct">Cancels the command.</param>
    internal async Task<int> Run(InvocationConfiguration io, string path, Func<TSite, string?> needs, SessionAccess<TSite, TApi>? access,
        Func<TApi, TSite, CancellationToken, Task<int>> run, CancellationToken ct)
    {
        var site = await ReadSite(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return ToolExitCodes.NoResult;
        }

        if (needs(site) is { } missing)
        {
            await io.Error.WriteLineAsync($"The {service.Name} site declaration {missing}".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        AccountCredential? credential = null;
        string? token = null;
        if (access is not null)
        {
            credential = access.Credential(site);
            if (credential is null)
            {
                await io.Error.WriteLineAsync($"The {service.Name} site declaration has no delegate section.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            token = service.AcceptToken(Secrets(credential.TokenReference));
            if (token is null)
            {
                await io.Error.WriteLineAsync(service.TokenRefused.AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(service.Timeout);
            using var handler = (openTransport ?? OperatorHttp.Handler)();
            using var http = new HttpClient(handler, disposeHandler: false);
            var api = service.Open(http, site, token);
            if (access is not null && credential is not null && await access.Refusal(api, site, credential.Account, timeout.Token).ConfigureAwait(false) is { } refusal)
            {
                await io.Error.WriteLineAsync(refusal.AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            return await run(api, site, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            var status = ex is HttpRequestException { StatusCode: { } code } ? $" (HTTP {(int)code})" : string.Empty;
            await io.Error.WriteLineAsync($"{service.Name} did not confirm the declared state{status}. Check {service.Check}; no state is assumed.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }

    private async Task<TSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await service.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message($"{service.Name} site declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
