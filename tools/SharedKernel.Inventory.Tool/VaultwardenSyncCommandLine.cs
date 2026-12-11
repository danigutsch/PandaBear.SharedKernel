using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that push a site's shared secrets into a Vaultwarden or Bitwarden-compatible organization collection as a non-human account.</summary>
internal static class VaultwardenSyncCommandLine
{
    /// <summary>Creates the <c>sync</c> command with its <c>plan</c>, <c>apply</c> and <c>verify</c> verbs, to be added under the <c>vaultwarden</c> command.</summary>
    internal static Command Create(VaultwardenOperator? operation = null)
    {
        var worker = operation ?? new();
        var sync = new Command("sync", "Converge the declared items of one organization collection from the site's encrypted store. Nothing undeclared is deleted or changed. The sync account needs the smallest organization role that may edit any collection: a manager with access to all collections (shown as a custom role with the edit-any-collection right). An administrator, an ordinary user and an owner are refused before any change; an owner is accepted only when the declaration creates the organization.");
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned vault declaration; secrets appear only as references." };
            var root = new Option<string?>("--root") { Description = "Directory that holds the encrypted files; defaults to the declaration's directory." };
            var identity = new Option<string?>("--age-identity") { Description = "Age identity file that decrypts the referenced values." };
            var inventory = new Option<string?>("--inventory") { Description = "Site inventory whose recipient policy is checked before any value is read." };
            var description = verb switch
            {
                "plan" => "Report pending work. Sends only reads and the sign-in that proves the credential.",
                "apply" => "Run the cryptographic self-test, register the account and create the organization only if declared, converge the collection, then read back and require a match.",
                _ => "Compare the server with the declaration, sending only reads and the sign-in; exits 1 on drift."
            };
            var command = new Command(verb, description) { site, root, identity, inventory };
            command.SetAction((parsed, ct) => worker.Run(parsed.InvocationConfiguration, verb,
                new VaultwardenRequest(parsed.GetRequiredValue(site), parsed.GetValue(root), parsed.GetValue(identity), parsed.GetValue(inventory)), ct));
            sync.Subcommands.Add(command);
        }

        return sync;
    }
}
