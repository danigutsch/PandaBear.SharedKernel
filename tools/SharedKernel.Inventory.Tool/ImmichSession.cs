using System.CommandLine;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads a declaration completely, checks that it has the section a command needs, then opens one nonredirecting transport and runs the command.</summary>
internal sealed class ImmichSession(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Validates the declaration before any credential is read or any request is made, then runs one command.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="needs">Returns a message when the declaration lacks what the command needs, otherwise <see langword="null"/>.</param>
    /// <param name="run">Runs the command against the declaration, a client for the instance and a reader of environment variables.</param>
    /// <param name="ct">Cancels the command.</param>
    internal async Task<int> Run(InvocationConfiguration io, string path, Func<ImmichSite, string?> needs, Func<ImmichSite, ImmichApi, Func<string, string?>, CancellationToken, Task<int>> run, CancellationToken ct)
    {
        var site = await ReadSite(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return 1;
        }

        if (needs(site) is { } missing)
        {
            await io.Error.WriteLineAsync(("The Immich site declaration " + missing).AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            using var handler = (openTransport ?? DnsRecordOperator.Transport)();
            using var http = new HttpClient(handler, disposeHandler: false);
            return await run(site, new ImmichApi(http, site.Server), readSecret ?? Environment.GetEnvironmentVariable, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (Unconfirmed(ex, ct))
        {
            var status = ex is HttpRequestException { StatusCode: { } code } ? $" (HTTP {(int)code})" : string.Empty;
            await io.Error.WriteLineAsync($"Immich did not confirm the declared state{status}. Check the credential, its permissions and the server; no state is assumed.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }
    }

    private static bool Unconfirmed(Exception ex, CancellationToken ct)
        => ex is HttpRequestException or IOException or JsonException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException && !ct.IsCancellationRequested;

    private static async Task<ImmichSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await ImmichSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid Immich site declaration: " + ex.Message : "Invalid Immich site declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
