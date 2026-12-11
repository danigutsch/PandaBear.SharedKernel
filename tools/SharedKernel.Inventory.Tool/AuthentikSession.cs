using System.CommandLine;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads a declaration, then its credential, then opens one short, nonredirecting, token-authenticated session.</summary>
internal sealed class AuthentikSession(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Validates the declaration completely before reading the token or making any request, then runs one command.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="section">Names the section the command needs, such as <c>protection</c>, and tests whether the declaration has it.</param>
    /// <param name="run">Runs the command against the open session.</param>
    /// <param name="ct">Cancels the command.</param>
    internal async Task<int> Run(InvocationConfiguration io, string path, (string Name, Func<AuthentikSite, bool> Present, AuthentikRole Role) section,
        Func<AuthentikApi, AuthentikSite, CancellationToken, Task<int>> run, CancellationToken ct)
    {
        var site = await ReadSite(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return 1;
        }

        if (!section.Present(site))
        {
            await io.Error.WriteLineAsync($"The Authentik site declaration has no {section.Name} section.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var credential = section.Role == AuthentikRole.Operator ? site.Operator : site.Delegate;
        if (credential is null)
        {
            await io.Error.WriteLineAsync("The Authentik site declaration has no delegate section.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var token = (readSecret ?? SiteCustody.Read)(credential.TokenReference)?.Trim();
        if (string.IsNullOrEmpty(token) || token.Length > 4096 || !token.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~' or '+' or '/' or '='))
        {
            await io.Error.WriteLineAsync("The Authentik API token named by the declaration is missing or malformed.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(300));
            using var handler = (openTransport ?? DnsRecordOperator.Transport)();
            using var http = new HttpClient(handler, disposeHandler: false);
            var api = new AuthentikApi(http, site.Server, token);
            var refusal = await AuthentikCaller.Refusal(api, credential.Account, section.Role, timeout.Token).ConfigureAwait(false);
            if (refusal is not null)
            {
                await io.Error.WriteLineAsync(refusal.AsMemory(), ct).ConfigureAwait(false);
                return 2;
            }

            return await run(api, site, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (Unconfirmed(ex, ct))
        {
            var status = ex is HttpRequestException { StatusCode: { } code } ? $" (HTTP {(int)code})" : string.Empty;
            await io.Error.WriteLineAsync($"Authentik did not confirm the declared state{status}. Check the token, its scope and the server; no state is assumed.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }
    }

    private static bool Unconfirmed(Exception ex, CancellationToken ct)
        => ex is HttpRequestException or IOException or JsonException or InvalidDataException or OperationCanceledException && !ct.IsCancellationRequested;

    private static async Task<AuthentikSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await AuthentikSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid Authentik site declaration: " + ex.Message : "Invalid Authentik site declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
