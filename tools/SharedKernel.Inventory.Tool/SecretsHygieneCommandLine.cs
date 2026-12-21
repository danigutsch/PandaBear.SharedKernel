using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds <c>secrets files verify</c>, <c>secrets doc generate</c> and <c>secrets doc verify</c>: the checks of a site's secrets that need no key and no secret value.</summary>
internal static class SecretsHygieneCommandLine
{
    /// <summary>Creates the <c>secrets</c> command.</summary>
    /// <param name="files">The store check, or <see langword="null"/> for the real <c>sops</c>.</param>
    public static Command Create(SecretsFilesOperator? files = null)
    {
        var filesOperator = files ?? new();
        var filesSite = new SiteOption("Versioned declaration with a files section.");
        var verifyFiles = new Command("verify", "Ask sops, with no key, whether every declared store is still encrypted. Exits 1 when a store is plaintext, and 2 when a store cannot be judged, none is found or sops is missing.") { filesSite };
        verifyFiles.SetAction(async (parsed, ct) => await filesOperator.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(filesSite), ct).ConfigureAwait(false));

        var generate = DocCommand("generate", "Render the registry reference between the declared marker lines of the document, and change nothing else.", true);
        var verify = DocCommand("verify", "Writes nothing. Exits 1 when the block between the marker lines differs from a fresh rendering.", false);
        return new Command("secrets", "Check a site's secrets without a key and without a value.")
        {
            new Command("files", "Check the encrypted stores of a site.") { verifyFiles },
            new Command("doc", "Render the registry reference of a runbook from a registry of names and metadata.") { generate, verify }
        };
    }

    private static Command DocCommand(string name, string description, bool write)
    {
        var site = new SiteOption("Versioned declaration with a document section.");
        var command = new Command(name, description) { site };
        command.SetAction(async (parsed, ct) => await SecretsDocOperator.Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), write, ct).ConfigureAwait(false));
        return command;
    }
}
