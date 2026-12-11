using System.CommandLine;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads a declaration, then its credential, then opens one short, nonredirecting, token-authenticated session.</summary>
internal sealed class ForgejoSession(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Validates the declaration completely before reading the token or making any request, then runs one command.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="section">Names the section the command needs, such as <c>protection</c>, and tests whether the declaration has it.</param>
    /// <param name="run">Runs the command against the open session.</param>
    /// <param name="ct">Cancels the command.</param>
    internal async Task<int> Run(InvocationConfiguration io, string path, (string Name, Func<ForgejoSite, bool> Present, Func<ForgejoSite, ForgejoRole> Role) section,
        Func<ForgejoApi, ForgejoSite, CancellationToken, Task<int>> run, CancellationToken ct)
    {
        var site = await ReadSite(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return 1;
        }

        if (!section.Present(site))
        {
            await io.Error.WriteLineAsync($"The Forgejo site declaration has no {section.Name} section.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var role = section.Role(site);
        var credential = role == ForgejoRole.SiteAdmin ? site.Operator : site.Delegate;
        if (credential is null)
        {
            await io.Error.WriteLineAsync("The Forgejo site declaration has no delegate section.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var token = (readSecret ?? SiteCustody.Read)(credential.TokenReference);
        if (string.IsNullOrWhiteSpace(token))
        {
            await io.Error.WriteLineAsync("The Forgejo API token named by the declaration is missing.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(120));
            using var handler = (openTransport ?? DnsRecordOperator.Transport)();
            using var http = new HttpClient(handler, disposeHandler: false);
            var api = new ForgejoApi(http, site.Server, token.Trim());
            var refusal = await ForgejoCaller.Refusal(api, credential.Account, role, timeout.Token).ConfigureAwait(false);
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
            await io.Error.WriteLineAsync($"Forgejo did not confirm the declared state{status}. Check the token, its scope and the server; no state is assumed.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }
    }

    private static bool Unconfirmed(Exception ex, CancellationToken ct)
        => ex is HttpRequestException or IOException or JsonException or InvalidOperationException or FormatException or InvalidDataException
            or ArgumentException or OperationCanceledException && !ct.IsCancellationRequested;

    private static async Task<ForgejoSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await ForgejoSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid Forgejo site declaration: " + ex.Message : "Invalid Forgejo site declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
