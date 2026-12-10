using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that complete the Jellyfin startup wizard and converge its administrator and settings from a private declaration.</summary>
internal static class JellyfinCommandLine
{
    /// <summary>Creates <c>jellyfin plan</c>, <c>jellyfin apply</c> and <c>jellyfin verify</c>.</summary>
    internal static Command Create(JellyfinOperator? operation = null)
    {
        var worker = operation ?? new();
        var root = new Command("jellyfin", "Complete the Jellyfin startup wizard and converge the administrator, settings, accounts and libraries from a private declaration.");
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned Jellyfin declaration with password environment variable references." };
            var description = verb switch
            {
                "plan" => "Report pending work. Sends only reads, plus the sign-ins that prove each credential.",
                "apply" => "Complete the wizard and converge what differs, then sign in afresh and require a match.",
                _ => "Compare the server with the declaration, sending only reads and sign-ins; exits 1 on drift."
            };
            var command = new Command(verb, description) { site };
            command.SetAction((parsed, ct) => worker.Run(parsed.InvocationConfiguration, verb, parsed.GetRequiredValue(site), ct));
            root.Subcommands.Add(command);
        }

        root.Subcommands.Add(JellyfinRestoreOperator.Create());
        return root;
    }
}
