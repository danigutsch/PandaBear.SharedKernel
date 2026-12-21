using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only <c>access-policy</c> commands.</summary>
internal static class AccessPolicyCommandLine
{
    /// <summary>Creates <c>access-policy apps verify</c> and <c>access-policy standby verify</c>.</summary>
    public static Command Create()
    {
        var root = new Command("access-policy", "Check what a site publishes against what it declares, in both directions. Every command reads files only.");
        root.Subcommands.Add(Group("apps", "Check each app's declared exposure against its observed configuration, and every observed published address against a declared entry.", AppAccessOperator.Verify));
        root.Subcommands.Add(Group("standby", "Check what the standby host publishes against its declared policy, and every published bind against a declared entry.", StandbyAccessOperator.Verify));
        return root;
    }

    private static Command Group(string name, string description, Func<InvocationConfiguration, string, CancellationToken, Task<int>> run)
    {
        var site = new SiteOption("Versioned access policy declaration.");
        var verify = new Command("verify", "Prints OK or FAIL per check and exits 1 when any check failed and 2 when an input could not be trusted.") { site };
        verify.SetAction(async (parsed, ct) => await run(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), ct).ConfigureAwait(false));
        return new Command(name, description) { verify };
    }
}
