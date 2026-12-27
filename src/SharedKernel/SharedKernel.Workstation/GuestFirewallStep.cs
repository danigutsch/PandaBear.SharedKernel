using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// Lets the guest ask for its address and reach the proxy through ufw, which must be active, and refuses everything else that comes in on the bridge
/// before any other rule can allow it.
/// </summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestFirewallStep(GuestRun run) : GuestStep("firewall", run)
{
    private const string Program = "/usr/sbin/ufw";

    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        Run.Programs.Require(Program);
        var status = await Status(cancellationToken).ConfigureAwait(false);
        switch (status.Split('\n')[0].TrimEnd())
        {
            case "Status: active":
                break;
            case "Status: inactive":
                // WHY: The stored rules have no effect then, and to enable ufw can close the host to its user.
                return StepObservation.Blocked("ufw is not active, so nothing on the host refuses the other traffic of the guest. Enable it first, for example with the ufw command of this tool.");
            default:
                return StepObservation.Blocked("ufw printed a status that is not understood.");
        }

        GuestFirewallRules rules = new(Run.Declaration.Network.Bridge, Run.Declaration.Proxy.Port);
        if (rules.AreFirst(status))
        {
            return StepObservation.Satisfied();
        }

        return rules.Conflict(status) is { } conflict
            ? StepObservation.Blocked($"ufw has the rule '{UntrustedText.Shown(conflict)}', and it adds no second rule for the same traffic. Delete that rule, and run this command again.")
            : StepObservation.Changes([Elevated($"put these ufw rules before every other one: {string.Join("; ", rules.Commands)}", async token => await PutFirst(rules, status, token).ConfigureAwait(false))]);
    }

    private async Task PutFirst(GuestFirewallRules rules, string status, CancellationToken cancellationToken)
    {
        foreach (var arguments in rules.Changes(status))
        {
            await Run.Programs.Run("The change of the ufw rules", [Program, .. arguments], cancellationToken).ConfigureAwait(false);
        }

        // WHY: ufw also succeeds when it skips a rule.
        if (!rules.AreFirst(await Status(cancellationToken).ConfigureAwait(false)))
        {
            throw new InvalidOperationException("ufw did not put the rules of the bridge first, so the guest could reach the host. Check 'sudo ufw status numbered'.");
        }
    }

    private async Task<string> Status(CancellationToken cancellationToken) =>
        await Run.Programs.Answer("The status of ufw", [Program, "status"], cancellationToken).ConfigureAwait(false);
}
