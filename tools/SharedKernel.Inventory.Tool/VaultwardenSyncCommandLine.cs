using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that push a site's shared secrets into a Vaultwarden or Bitwarden-compatible organization collection as a non-human account.</summary>
internal static class VaultwardenSyncCommandLine
{
    /// <summary>Creates the <c>sync</c> command with its <c>plan</c>, <c>apply</c> and <c>verify</c> verbs, to be added under the <c>vaultwarden</c> command.</summary>
    public static Command Create(VaultwardenOperator? operation = null)
    {
        var worker = operation ?? new();
        var sync = new Command("sync", "Converge the declared items of one organization collection from the site's encrypted store. Nothing undeclared is deleted or changed. The sync account needs the smallest organization role that may edit any collection: a manager with access to all collections (shown as a custom role with the edit-any-collection right). An administrator, an ordinary user and an owner are refused before any change; an owner is accepted only when the declaration creates the organization.");
        var root = new Option<string?>("--root") { Description = "Directory that holds the encrypted files; defaults to the declaration's directory." };
        var identity = new Option<string?>("--age-identity") { Description = "Age identity file that decrypts the referenced values." };
        var inventory = new Option<string?>("--inventory") { Description = "Site inventory whose recipient policy is checked before any value is read." };
        DeclaredStateCommand.Add(sync, "Private versioned vault declaration; secrets appear only as references.",
        [
            new("plan", "Report pending work. Sends only reads and the sign-in that proves the credential."),
            new("apply", "Run the cryptographic self-test, register the account and create the organization only if declared, converge the collection, then read back and require a match."),
            new("verify", "Compare the server with the declaration, sending only reads and the sign-in; exits 1 on drift."),
        ], async (parsed, verb, site, ct) => await worker.Run(parsed.InvocationConfiguration, verb, new VaultwardenRequest(site, parsed.GetValue(root), parsed.GetValue(identity), parsed.GetValue(inventory)), ct).ConfigureAwait(false),
            (_, command) =>
            {
                command.Options.Add(root);
                command.Options.Add(identity);
                command.Options.Add(inventory);
            });

        return sync;
    }
}
