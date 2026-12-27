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

        // WHY: The rules of this step and the next one let the guest reach whatever listens at the address of the proxy.
        GuestProxyAddress proxy = new(Run);
        var network = await Run.Provider.BridgeAddress(cancellationToken).ConfigureAwait(false) is { } address
            ? GuestNetwork.Parse(address, Run.Declaration.Network.GuestHostNumber)
            : null;
        var mayListen = await proxy.Check(network, cancellationToken).ConfigureAwait(false);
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
        if (await DefaultProblem(cancellationToken).ConfigureAwait(false) is { } problem)
        {
            return StepObservation.Blocked(problem);
        }

        if (rules.Unknown(status) is { } unknown)
        {
            return StepObservation.Blocked($"ufw prints the rule '{UntrustedText.Shown(unknown)}' before '{rules.Refusal}', and it is not understood, so it may let the guest in. Move it behind that rule or delete it, and run this command again.");
        }

        if (rules.AreFirst(status))
        {
            return StepObservation.Satisfied();
        }

        return rules.Conflict(status) is { } conflict
            ? StepObservation.Blocked($"ufw has the rule '{UntrustedText.Shown(conflict)}', and it adds no second rule for the same traffic. Delete that rule, and run this command again.")
            : StepObservation.Changes([Elevated($"put these ufw rules before every other one: {string.Join("; ", rules.Commands)}", async token =>
            {
                proxy.RequireFree(network, mayListen);
                await PutFirst(rules, token).ConfigureAwait(false);
            })]);
    }

    // WHY: ufw that gets IPv6 later has no rule for it, and then only the default decides.
    private async Task<string?> DefaultProblem(CancellationToken cancellationToken)
    {
        var status = await Run.Programs.Answer("The defaults of ufw", [Program, "status", "verbose"], cancellationToken).ConfigureAwait(false);
        return HostProgram.Lines(status).Any(static line =>
            line.StartsWith("Default: deny (incoming)", StringComparison.Ordinal) || line.StartsWith("Default: reject (incoming)", StringComparison.Ordinal))
            ? null
            : "ufw does not refuse incoming traffic by default, so traffic that no rule names, also over IPv6, reaches the host. Allow what you use first, such as SSH. Then run 'sudo ufw default deny incoming' and this command again.";
    }

    private async Task PutFirst(GuestFirewallRules rules, CancellationToken cancellationToken)
    {
        // WHY: The first rule for IPv6 shows that ufw handles it, and only then the refusing rule can be found missing there.
        const int Rounds = 2;
        for (var round = 0; round < Rounds; round++)
        {
            foreach (var (command, isPresent) in rules.Changes(await Status(cancellationToken).ConfigureAwait(false)))
            {
                await (isPresent ? Move(command, cancellationToken) : Ufw($"prepend {command}", cancellationToken)).ConfigureAwait(false);
            }
        }

        // WHY: ufw also succeeds when it skips a rule.
        if (!rules.AreFirst(await Status(cancellationToken).ConfigureAwait(false)))
        {
            throw new InvalidOperationException("ufw did not put the rules of the bridge first, so the guest could reach the host. Check 'sudo ufw status numbered'.");
        }
    }

    /// <summary>Moves a rule to the top. ufw skips a rule that it has, so the rule is missing for a moment, which no cancellation may prolong.</summary>
    private async Task Move(string command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Ufw($"delete {command}", CancellationToken.None).ConfigureAwait(false);
        try
        {
            await Ufw($"prepend {command}", CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            throw new InvalidOperationException($"{exception.Message} {await AddBack(command).ConfigureAwait(false)}", exception);
        }
    }

    /// <summary>Adds a rule behind the others, and returns what became of it.</summary>
    private async Task<string> AddBack(string command)
    {
        try
        {
            await Ufw(command, CancellationToken.None).ConfigureAwait(false);
            return $"The rule '{command}' is present, but not before every other one. Run this command again.";
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            return $"The rule '{command}' may be missing. Add it with 'sudo ufw prepend {command}'.";
        }
    }

    private async Task Ufw(string command, CancellationToken cancellationToken) =>
        await Run.Programs.Run("The change of the ufw rules", [Program, .. command.Split(' ')], cancellationToken).ConfigureAwait(false);

    private async Task<string> Status(CancellationToken cancellationToken) =>
        await Run.Programs.Answer("The status of ufw", [Program, "status"], cancellationToken).ConfigureAwait(false);
}
