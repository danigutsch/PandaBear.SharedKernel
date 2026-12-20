using System.CommandLine;
using SharedKernel.CommandLine;
using System.Text.Json.Nodes;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Plans, applies and verifies Forgejo branch protection from a declaration. <c>plan</c> and <c>verify</c> only read. <c>apply</c> creates or patches
/// the declared rules, then reads everything again and requires a match. A rule on a status context that no commit status of the repository has ever
/// reported is refused, because it would block every pull request forever while the settings page still read correct. Undeclared rules are reported
/// and never deleted.
/// </summary>
internal sealed class ForgejoProtectionOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private readonly ForgejoSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>plan</c>, <c>apply</c> and <c>verify</c> under <paramref name="parent"/>.</summary>
    public static void AddCommands(Command parent, ForgejoProtectionOperator? operation = null)
    {
        var worker = operation ?? new();
        DeclaredStateCommand.Add(parent, "Private versioned Forgejo declaration with a protection section and an API token reference.",
        [
            new("plan", "Read branch protection and report what apply would change. Exits 1 only when a rule would be refused."),
            new("apply", "Create or patch the declared rules, then read back and require a match. Never deletes a rule."),
            new("verify", "Read branch protection and exit 1 on any drift or refusal."),
        ], async (args, verb, site, ct) => await worker.session.Run(args.InvocationConfiguration, site, ("protection", static declared => declared.Rules is not null, static _ => ForgejoRole.SiteAdmin),
            async (api, declared, token) => await Execute(args.InvocationConfiguration.Output, api, declared, verb, token).ConfigureAwait(false), ct).ConfigureAwait(false));
    }

    private static async Task<int> Execute(TextWriter output, ForgejoApi api, ForgejoSite site, string verb, CancellationToken ct)
    {
        var plan = await ForgejoProtectionPlanner.Build(api, site.Rules!, site.Unprotected, ct).ConfigureAwait(false);
        if (verb != "apply")
        {
            await plan.Report(output, ct).ConfigureAwait(false);
            await output.WriteLineAsync((plan.Converged ? "No changes." : plan.Problems.Count > 0 ? "Refused: nothing could be applied." : "Pending changes.").AsMemory(), ct).ConfigureAwait(false);
            return plan.Problems.Count > 0 || (verb == "verify" && !plan.Converged) ? 1 : 0;
        }

        if (plan.Problems.Count > 0)
        {
            await plan.Report(output, ct).ConfigureAwait(false);
            await output.WriteLineAsync("Refused: no change was made.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        foreach (var rule in plan.Creates)
        {
            await api.Send(HttpMethod.Post, $"repos/{rule.Repository}/branch_protections", rule.Payload(creating: true), ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {rule.Repository}: rule for branch '{rule.Branch}' created".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var change in plan.Updates)
        {
            await api.Send(HttpMethod.Patch, $"repos/{change.Rule.Repository}/branch_protections/{Uri.EscapeDataString(change.RuleName!)}", change.Rule.Payload(creating: false), ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {change.Rule.Repository}: rule '{change.RuleName}' updated".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var change in plan.Settings)
        {
            await api.Send(HttpMethod.Patch, $"repos/{change.Rule.Repository}", new JsonObject { ["default_delete_branch_after_merge"] = change.Rule.DeleteBranchAfterMerge }, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {change.Rule.Repository}: repository setting updated".AsMemory(), ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync("--- re-verify ---".AsMemory(), ct).ConfigureAwait(false);
        var final = await ForgejoProtectionPlanner.Build(api, site.Rules!, site.Unprotected, ct).ConfigureAwait(false);
        await final.Report(output, ct).ConfigureAwait(false);
        await output.WriteLineAsync((final.Converged ? "Branch protection verified." : "The read-back did not match the declaration.").AsMemory(), ct).ConfigureAwait(false);
        return final.Converged ? 0 : 1;
    }
}
