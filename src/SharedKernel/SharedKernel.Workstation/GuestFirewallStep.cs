using System.Globalization;
using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Lets the guest ask for its address and reach the proxy through ufw. The rules follow from the bridge and the port of the proxy.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestFirewallStep(GuestRun run) : GuestStep("firewall", run)
{
    private const string Program = "/usr/sbin/ufw";

    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        Run.Programs.Require(Program);
        var added = HostProgram.Lines(await Run.Programs.Run("The list of the ufw rules", [Program, "show", "added"], cancellationToken).ConfigureAwait(false));
        return StepGuard.Planned([.. Rules().Where(rule => !added.Contains("ufw " + rule, StringComparer.Ordinal)).Select(Add)]);
    }

    private IEnumerable<string> Rules()
    {
        var bridge = Run.Declaration.Network.Bridge;
        yield return $"allow in on {bridge} to any port 67 proto udp";
        yield return string.Create(CultureInfo.InvariantCulture, $"allow in on {bridge} to any port {Run.Declaration.Proxy.Port} proto tcp");
    }

    private PlannedChange Add(string rule) => Elevated(
        $"add the ufw rule: {rule}", async token => await Run.Programs.Run("The change of the ufw rules", [Program, .. rule.Split(' ')], token).ConfigureAwait(false));
}
