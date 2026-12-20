using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that complete the Jellyfin startup wizard and converge its administrator and settings from a private declaration.</summary>
internal static class JellyfinCommandLine
{
    /// <summary>Creates <c>jellyfin plan</c>, <c>jellyfin apply</c> and <c>jellyfin verify</c>.</summary>
    public static Command Create(JellyfinOperator? operation = null)
    {
        var worker = operation ?? new();
        var root = new Command("jellyfin", "Complete the Jellyfin startup wizard and converge the administrator, settings, accounts and libraries from a private declaration.");
        DeclaredStateCommand.Add(root, "Private versioned Jellyfin declaration with password environment variable references.",
        [
            new("plan", "Report pending work. Sends only reads, plus the sign-ins that prove each credential."),
            new("apply", "Complete the wizard and converge what differs, then sign in afresh and require a match."),
            new("verify", "Compare the server with the declaration, sending only reads and sign-ins; exits 1 on drift."),
        ], async (parsed, verb, site, ct) => await worker.Run(parsed.InvocationConfiguration, verb, site, ct).ConfigureAwait(false));

        root.Subcommands.Add(JellyfinRestoreOperator.Create());
        return root;
    }
}
