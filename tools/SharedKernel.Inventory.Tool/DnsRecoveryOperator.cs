using System.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Plans, verifies and applies one scoped override on a secondary DNS server. An override is a small child zone named exactly like the service name, holding one
/// address record; the parent zone is never converted or deleted and nothing is ever deleted. Only the names the declaration lists can be selected, the zone and
/// record must be the recovery's own, and <c>apply</c> needs <c>--ack</c> because the controller, not this tool, proves isolation and readiness.
/// </summary>
/// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the direct non-redirecting one.</param>
/// <param name="readSecret">Reads an environment variable, or <see langword="null"/> for the process environment.</param>
internal sealed class DnsRecoveryOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private const string Failed = "Recovery DNS failed; inspect the secondary DNS server securely. No automatic rollback was performed.";

    /// <summary>Runs one verb and returns the process exit code.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="verb"><c>plan</c>, <c>verify</c> or <c>apply</c>.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="service">The service key whose name is overridden.</param>
    /// <param name="target">The target key whose address the name points at.</param>
    /// <param name="acknowledged">Whether the operator acknowledged the mutation.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Run(InvocationConfiguration io, string verb, string path, string service, string target, bool acknowledged, CancellationToken ct)
    {
        DnsRecoveryDeclaration site;
        try
        {
            site = await DnsRecoveryDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync("Invalid recovery DNS declaration.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (!site.Names.TryGetValue(service, out var name) || !site.Targets.TryGetValue(target, out var address))
        {
            await io.Error.WriteLineAsync("Select a service and a target that the declaration lists.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (verb == "apply" && !acknowledged)
        {
            await io.Error.WriteLineAsync("apply requires --ack, after isolation and readiness have been verified.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var password = SmokeSecret.Read(readSecret ?? SiteCustody.Read, site.Admin.PasswordRef);
        if (password is null)
        {
            await io.Error.WriteLineAsync("The secondary DNS credential is missing.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var record = new AuthoritativeDnsRecord(name, new DnsAddressData(address), site.Ttl, false, site.Owner);
        return await Execute(io, verb, (service, target, record), site.Admin, password, ct).ConfigureAwait(false);
    }

    private async Task<int> Execute(InvocationConfiguration io, string verb, (string Service, string Target, AuthoritativeDnsRecord Record) selection, TechnitiumAdmin admin, string password, CancellationToken ct)
    {
        try
        {
            using var handler = (openTransport ?? OperatorHttp.Handler)();
            using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = admin.Origin };
            var session = new TechnitiumApi(http);
            await session.Login(admin.User, password, ct).ConfigureAwait(false);
            try
            {
                var api = new DnsRecoveryApi(session);
                var plan = await DnsRecoveryPlan.Read(api, selection.Record, ct).ConfigureAwait(false);
                if (verb == "apply")
                {
                    plan = await plan.Apply(api, ct).ConfigureAwait(false);
                }

                await io.Output.WriteLineAsync(DnsRecoveryReport.Create(verb, selection.Service, selection.Target, plan).ToJsonString().AsMemory(), ct).ConfigureAwait(false);
                return verb == "verify" && !plan.Converged ? 1 : 0;
            }
            finally
            {
                await session.Logout(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (DnsRecoveryRefusal refusal)
        {
            await io.Error.WriteLineAsync(refusal.Message.AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (TechnitiumPrivilegeRefusal refusal)
        {
            await io.Error.WriteLineAsync(refusal.Message.AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            await io.Error.WriteLineAsync(Failed.AsMemory(), ct).ConfigureAwait(false);
            return ex is ReadbackMismatchException ? ToolExitCodes.Failed : ToolExitCodes.NoResult;
        }
    }
}
