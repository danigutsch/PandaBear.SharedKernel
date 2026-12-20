using System.CommandLine;
using System.Text.Json.Nodes;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, verifies and applies one site's declared Technitium blocking policy.</summary>
/// <remarks>
/// <c>plan</c> and <c>verify</c> only read. <c>apply</c> refuses a design-only declaration, adds missing zone entries and never removes an
/// undeclared one, replaces the server's block-list URL and bypass lists with the declared ones, then reads everything again and
/// succeeds only when the independent readback and the resolution proof both hold.
/// </remarks>
internal sealed class AdblockOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    private const int DownloadAttempts = 36;
    private const string Unconfirmed = "Technitium did not confirm the declared blocking policy. Check administration access and the native responses.";
    private static readonly TimeSpan DownloadInterval = TimeSpan.FromSeconds(5);

    /// <summary>Runs one verb against the declaration at <paramref name="path"/> and returns the process exit code.</summary>
    public async Task<int> Run(InvocationConfiguration io, string verb, string path, CancellationToken ct)
    {
        AdblockDeclaration site;
        try
        {
            site = await AdblockDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync("Invalid Technitium adblock declaration.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (verb == "apply" && !site.Enforce)
        {
            var refusal = new JsonObject
            {
                ["error"] = "apply refused: the declaration is mode design_only",
                ["reason"] = "apply changes the server only when the declaration sets mode: enforce; flip the mode deliberately after reviewing verify output",
                ["future_apply_prerequisites"] = AdblockPlan.Names(site.Prerequisites)
            };
            await io.Error.WriteLineAsync(refusal.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var password = (readSecret ?? SiteCustody.Read)(site.Admin.PasswordRef);
        if (string.IsNullOrEmpty(password))
        {
            await io.Error.WriteLineAsync(Unconfirmed.AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        try
        {
            using var handler = (openTransport ?? OperatorHttp.Handler)();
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
            return ToolExitCodes.NoResult;
        }

        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            await io.Error.WriteLineAsync(Unconfirmed.AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }

    private async Task<int> Execute(TextWriter output, AdblockApi api, AdblockDeclaration site, string verb, CancellationToken ct)
    {
        var plan = AdblockPlan.Create(site, await api.Read(ct).ConfigureAwait(false));
        if (verb == "plan")
        {
            await Write(output, AdblockReport.Create(verb, plan.Compliant && plan.Changes == 0, site, plan, null, null), ct).ConfigureAwait(false);
            return 0;
        }

        JsonArray? actions = null;
        if (verb == "apply")
        {
            actions = await Apply(api, site, plan, ct).ConfigureAwait(false);
            plan = AdblockPlan.Create(site, await api.Read(ct).ConfigureAwait(false));
        }

        var proof = await AdblockProof.Take(api, site, plan.Live, ct).ConfigureAwait(false);
        var ok = plan.Compliant && proof.Ok && (verb != "apply" || plan.Changes == 0);
        await Write(output, AdblockReport.Create(verb, ok, site, plan, proof, actions), ct).ConfigureAwait(false);
        return ok ? 0 : 1;
    }

    private async Task<JsonArray> Apply(AdblockApi api, AdblockDeclaration site, AdblockPlan plan, CancellationToken ct)
    {
        var actions = plan.Actions();
        if (plan.SettingsChange)
        {
            await api.SetBlocking(site, ct).ConfigureAwait(false);
        }

        foreach (var name in plan.Allow.Missing)
        {
            await api.AddEntry("allowed", name, ct).ConfigureAwait(false);
        }

        foreach (var name in plan.Block.Missing)
        {
            await api.AddEntry("blocked", name, ct).ConfigureAwait(false);
        }

        if (plan.Download)
        {
            await api.ForceUpdate(ct).ConfigureAwait(false);
            actions.Add((JsonNode?)new JsonObject { ["action"] = "wait_for_block_lists", ["block_list_zone_count"] = await WaitForBlockLists(api, ct).ConfigureAwait(false) });
        }

        return actions;
    }

    // The timeout is a backstop: a URL that never answers must not hold the command open, so zero is returned and the proof reports it.
    private async Task<int> WaitForBlockLists(AdblockApi api, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= DownloadAttempts; attempt++)
        {
            var zones = await api.BlockListZones(ct).ConfigureAwait(false);
            if (zones > 0)
            {
                return zones;
            }

            if (attempt < DownloadAttempts)
            {
                await (delay ?? (async (wait, token) => await Task.Delay(wait, TimeProvider.System, token).ConfigureAwait(false)))(DownloadInterval, ct).ConfigureAwait(false);
            }
        }

        return 0;
    }

    private static async Task Write(TextWriter output, JsonObject report, CancellationToken ct)
        => await output.WriteLineAsync(report.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
}
