using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Groups the reusable Technitium policy commands.</summary>
internal static class TechnitiumCommandLine
{
    /// <summary>Creates the <c>technitium</c> command with its blocking and metrics token groups.</summary>
    internal static Command Create(AdblockOperator? adblock = null, MetricsTokenOperator? metrics = null)
    {
        var blocking = new Command("adblock", "Plan, verify and apply a declared blocking policy.");
        AdblockCommandLine.Add(blocking, adblock);
        var token = new Command("metrics-token", "Mint and verify the view-only metrics scrape token.");
        MetricsTokenOperator.AddCommands(token, metrics);
        return new Command("technitium", "Reconcile Technitium site policy that DNS record management does not cover.") { blocking, token };
    }
}
