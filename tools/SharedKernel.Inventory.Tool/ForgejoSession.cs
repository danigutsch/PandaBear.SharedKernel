using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Runs one Forgejo command in a <see cref="ProtectedSession{TSite, TApi}"/> as the site administrator or the delegate.</summary>
internal sealed class ForgejoSession(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private static readonly ProtectedService<ForgejoSite, ForgejoApi> Service = new("Forgejo", ForgejoSite.Read,
        static value => string.IsNullOrWhiteSpace(value) ? null : value.Trim(), "The Forgejo API token named by the declaration is missing.", TimeSpan.FromSeconds(120),
        static (http, site, token) => new ForgejoApi(http, site.Server, token!), "the token, its scope and the server");

    private readonly ProtectedSession<ForgejoSite, ForgejoApi> session = new(Service, openTransport, readSecret);

    /// <summary>Validates the declaration completely before reading the token or making any request, then runs one command.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="path">The declaration path.</param>
    /// <param name="section">Names the section the command needs, such as <c>protection</c>, tests whether the declaration has it, and chooses the role it runs as.</param>
    /// <param name="run">Runs the command against the open session.</param>
    /// <param name="ct">Cancels the command.</param>
    public async Task<int> Run(InvocationConfiguration io, string path, (string Name, Func<ForgejoSite, bool> Present, Func<ForgejoSite, ForgejoRole> Role) section,
        Func<ForgejoApi, ForgejoSite, CancellationToken, Task<int>> run, CancellationToken ct)
        => await session.Run(io, path, site => section.Present(site) ? null : $"has no {section.Name} section.",
            new(site => section.Role(site) == ForgejoRole.SiteAdmin ? site.Operator : site.Delegate,
                async (api, site, account, token) => await ForgejoCaller.Refusal(api, account, section.Role(site), token).ConfigureAwait(false)),
            run, ct).ConfigureAwait(false);
}
