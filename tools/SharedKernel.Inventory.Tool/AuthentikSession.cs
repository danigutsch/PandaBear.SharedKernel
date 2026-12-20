using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Runs one Authentik command in a <see cref="ProtectedSession{TSite, TApi}"/> as the operator or the delegate.</summary>
internal sealed class AuthentikSession(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private static readonly ProtectedService<AuthentikSite, AuthentikApi> Service = new("Authentik", AuthentikSite.Read, Token,
        "The Authentik API token named by the declaration is missing or malformed.", TimeSpan.FromSeconds(300),
        static (http, site, token) => new AuthentikApi(http, site.Server, token!), "the token, its scope and the server");

    private readonly ProtectedSession<AuthentikSite, AuthentikApi> session = new(Service, openTransport, readSecret);

    /// <summary>Validates the declaration completely before reading the token or making any request, then runs one command.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="section">Names the section the command needs, such as <c>protection</c>, tests whether the declaration has it, and names the role it runs as.</param>
    /// <param name="run">Runs the command against the open session.</param>
    /// <param name="ct">Cancels the command.</param>
    public async Task<int> Run(InvocationConfiguration io, string path, (string Name, Func<AuthentikSite, bool> Present, AuthentikRole Role) section,
        Func<AuthentikApi, AuthentikSite, CancellationToken, Task<int>> run, CancellationToken ct)
        => await session.Run(io, path, site => section.Present(site) ? null : $"has no {section.Name} section.",
            new(site => section.Role == AuthentikRole.Operator ? site.Operator : site.Delegate, async (api, _, account, token) => await AuthentikCaller.Refusal(api, account, section.Role, token).ConfigureAwait(false)),
            run, ct).ConfigureAwait(false);

    private static string? Token(string? value)
        => value?.Trim() is { Length: > 0 and <= 4096 } token && token.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~' or '+' or '/' or '=') ? token : null;
}
