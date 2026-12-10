using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, verifies and applies one site's declared Technitium DHCP scope.</summary>
/// <remarks>
/// <c>plan</c> and <c>verify</c> only read. Creating the scope is the cutover to this server becoming the network's DHCP server, so <c>apply</c>
/// refuses, before it reads a credential, unless the declaration sets <c>cutover: true</c> and states that clients can reach the server.
/// Reservations are added and removed one at a time and an undeclared reservation is reported, never removed.
/// <c>apply</c> reads the scope again and succeeds only when the readback matches.
/// </remarks>
internal sealed class DhcpOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private const string Unconfirmed = "Technitium did not confirm the declared DHCP scope. Check administration access and the native responses.";

    /// <summary>Runs one verb against the declaration at <paramref name="path"/> and returns the process exit code.</summary>
    internal async Task<int> Run(InvocationConfiguration io, string verb, string path, CancellationToken ct)
    {
        DhcpDeclaration site;
        try
        {
            site = await DhcpDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        {
            await io.Error.WriteLineAsync("Invalid Technitium DHCP declaration.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        if (verb == "summary")
        {
            await io.Output.WriteLineAsync(DhcpReport.Summary(site).ToJsonString().AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        if (verb == "apply" && Refusal(site) is { } reason)
        {
            await io.Error.WriteLineAsync(new JsonObject { ["refused"] = reason }.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
            return 2;
        }

        var password = (readSecret ?? SiteCustody.Read)(site.Admin.PasswordRef);
        if (string.IsNullOrEmpty(password))
        {
            await io.Error.WriteLineAsync(Unconfirmed.AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            using var handler = (openTransport ?? DnsRecordOperator.Transport)();
            using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = site.Admin.Origin };
            var session = new TechnitiumApi(http);
            await session.Login(site.Admin.User, password, ct).ConfigureAwait(false);
            try
            {
                return await Execute(io.Output, new(session), site, verb, ct).ConfigureAwait(false);
            }
            finally
            {
                await session.Logout(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (TechnitiumPrivilegeRefusal refusal)
        {
            await io.Error.WriteLineAsync(refusal.Message.AsMemory(), ct).ConfigureAwait(false);
            return TechnitiumPrivilegeRefusal.ExitCode;
        }

        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
        {
            await io.Error.WriteLineAsync(Unconfirmed.AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }

    private static string? Refusal(DhcpDeclaration site)
        => !site.Cutover ? "cutover: false. Creating or changing the scope makes this server the network's DHCP server, and the existing server still serves the segment. Switch the other server off, then set cutover: true."
            : !site.Reachable ? "The declaration says the server is neither on the host network nor publishing 67/udp, so a scope created now would answer no client. Fix the listener first."
            : null;

    private static async Task<int> Execute(TextWriter output, DhcpApi api, DhcpDeclaration site, string verb, CancellationToken ct)
    {
        var plan = DhcpPlan.Create(site, await api.Read(site.Scope.Name, ct).ConfigureAwait(false));
        JsonArray? actions = verb == "plan" ? plan.Actions() : null;
        if (verb == "apply")
        {
            actions = plan.Actions();
            await Apply(api, site, plan, ct).ConfigureAwait(false);
            plan = DhcpPlan.Create(site, await api.Read(site.Scope.Name, ct).ConfigureAwait(false));
        }

        await output.WriteLineAsync(DhcpReport.Create(verb, plan.Ok, site, plan, actions).ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        return verb == "plan" || plan.Ok ? 0 : 1;
    }

    // A changed address is a remove plus an add: the native API keys a reserved lease by hardware address and has no update verb.
    private static async Task Apply(DhcpApi api, DhcpDeclaration site, DhcpPlan plan, CancellationToken ct)
    {
        if (plan.ScopeChange)
        {
            await api.Set(site.Scope, ct).ConfigureAwait(false);
        }

        foreach (var reservation in plan.Missing)
        {
            await api.Add(site.Scope.Name, reservation, ct).ConfigureAwait(false);
        }

        foreach (var drift in plan.Drifted)
        {
            await api.Remove(site.Scope.Name, drift.Declared.Mac, ct).ConfigureAwait(false);
            await api.Add(site.Scope.Name, drift.Declared, ct).ConfigureAwait(false);
        }
    }
}
