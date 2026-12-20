using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Runs one Immich command in a <see cref="ProtectedSession{TSite, TApi}"/>. The command signs in itself with the credentials it reads, so the session sends no token.</summary>
internal sealed class ImmichSession(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private static readonly ProtectedService<ImmichSite, ImmichApi> Service = new("Immich", ImmichSite.Read, static _ => null, string.Empty, Timeout.InfiniteTimeSpan,
        static (http, site, _) => new ImmichApi(http, site.Server), "the credential, its permissions and the server");

    private readonly ProtectedSession<ImmichSite, ImmichApi> session = new(Service, openTransport, readSecret);

    /// <summary>Validates the declaration before any credential is read or any request is made, then runs one command.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="needs">Returns what the declaration lacks for the command, or <see langword="null"/>.</param>
    /// <param name="run">Runs the command against the declaration, a client for the instance and a reader of credentials.</param>
    /// <param name="ct">Cancels the command.</param>
    public async Task<int> Run(InvocationConfiguration io, string path, Func<ImmichSite, string?> needs, Func<ImmichSite, ImmichApi, Func<string, string?>, CancellationToken, Task<int>> run, CancellationToken ct)
        => await session.Run(io, path, needs, null, async (api, site, token) => await run(site, api, session.Secrets, token).ConfigureAwait(false), ct).ConfigureAwait(false);
}
