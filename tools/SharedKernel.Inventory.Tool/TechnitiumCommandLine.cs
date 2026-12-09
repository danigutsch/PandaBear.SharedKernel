using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Groups the reusable Technitium policy commands.</summary>
internal static class TechnitiumCommandLine
{
    /// <summary>Creates the <c>technitium</c> command with its blocking, metrics token, DHCP and administrator password groups.</summary>
    internal static Command Create(AdblockOperator? adblock = null, MetricsTokenOperator? metrics = null, DhcpOperator? dhcp = null, AdminPasswordOperator? password = null)
    {
        var blocking = new Command("adblock", "Plan, verify and apply a declared blocking policy.");
        AdblockCommandLine.Add(blocking, adblock);
        var token = new Command("metrics-token", "Mint and verify the view-only metrics scrape token.");
        MetricsTokenOperator.AddCommands(token, metrics);
        var scope = new Command("dhcp", "Summarise, plan, verify and apply a declared DHCP scope and its reservations.");
        DhcpCommandLine.Add(scope, dhcp);
        var admin = new Command("admin-password", "Change the administrator password from a previous value to the declared one and prove it.");
        AdminPasswordOperator.AddCommands(admin, password);
        return new Command("technitium", "Reconcile Technitium site policy that DNS record management does not cover.") { blocking, token, scope, admin };
    }
}
