using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.InfrastructureInventory.Sops;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using ResultError = SharedKernel.Results.ResultError;
using ResultErrorCodes = SharedKernel.Results.ResultErrorCodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only inventory command tree.</summary>
internal static class InventoryCommandLine
{
    /// <summary>Creates commands that read the operator-supplied site file.</summary>
    public static RootCommand Create(SiteStoreTools? custodyTools = null)
    {
        var site = new SiteOption("Path to a versioned site YAML file.");
        var connection = new Option<string>("--connection-network") { Description = "Use addresses on this network for Ansible connections." };
        var document = new Option<string>("--document") { Description = "Render the named private group_vars or .chezmoidata document." };
        var validate = new Command("validate", "Check the site schema, references and hardware requirements.") { site };
        var checkSecrets = new Command("check-secrets", "Check the declared encrypted files and their complete recipient sets.") { site };
        var list = new Command("list-documents", "List declared native variable documents in ordinal order.") { site };
        var render = new Command("render", "Write the Ansible host inventory or a declared variable document to standard output.") { site, connection, document };
        list.SetAction(async (parsed, token) => await Execute(parsed, parsed.GetRequiredValue(site), null, null, token).ConfigureAwait(false));
        validate.SetAction(async (parsed, token) => await Execute(parsed, parsed.GetRequiredValue(site), null, null, token).ConfigureAwait(false));
        checkSecrets.SetAction(async (parsed, token) => await Execute(parsed, parsed.GetRequiredValue(site), null, null, token).ConfigureAwait(false));
        render.SetAction(async (parsed, token) => await Execute(parsed, parsed.GetRequiredValue(site), parsed.GetValue(connection), parsed.GetValue(document), token).ConfigureAwait(false));
        var root = new RootCommand("Validate and render infrastructure inventories.") { validate, render, checkSecrets, list };
        foreach (var operation in InventoryOperationCommands.Create())
        {
            root.Subcommands.Add(operation);
        }

        root.Directives.Add(new DiagramDirective());
        new CustodyOptions().Attach(root, custodyTools ?? SiteStoreTools.System);
        return root;
    }

    private static async Task<int> Execute(ParseResult parsed, string path, string? network, string? document, CancellationToken token)
    {
        var error = parsed.InvocationConfiguration.Error;
        var inventory = await InventoryYamlReader.ReadFile(path, token).ConfigureAwait(false);
        if (inventory.TryGetError(out var invalid))
        {
            return Report(error, invalid);
        }

        if (parsed.CommandResult.Command.Name == "check-secrets")
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            var result = await InventorySecretVerifier.Verify(inventory.Value, directory, token).ConfigureAwait(false);
            if (result.TryGetError(out var differences))
            {
                // WHY: The declaration was read, so every finding is about an encrypted file that is not as declared.
                _ = Report(error, differences);
                return ToolExitCodes.Failed;
            }

            return ToolExitCodes.Success;
        }

        return parsed.CommandResult.Command.Name switch
        {
            "list-documents" => await InventoryProjectionCommands.List(parsed.InvocationConfiguration.Output, inventory.Value, token).ConfigureAwait(false),
            "render" => await InventoryProjectionCommands.Render(parsed.InvocationConfiguration, inventory.Value, network, document, token).ConfigureAwait(false),
            _ => 0
        };
    }

    /// <summary>
    /// Writes the diagnostics of a failure and returns its exit code: <see cref="ToolExitCodes.Failed"/> for a conflict, which says that the observed state
    /// differs from the declared one, and <see cref="ToolExitCodes.NoResult"/> for everything else.
    /// </summary>
    public static int Report(TextWriter writer, ResultError error)
    {
        if (error.ValidationErrors is { Count: > 0 } fields)
        {
            foreach (var (field, messages) in fields)
            {
                foreach (var message in messages)
                {
                    writer.WriteLine($"{field}: {message}");
                }
            }
        }
        else
        {
            writer.WriteLine(error.Detail);
        }

        return error.Code == ResultErrorCodes.Conflict ? ToolExitCodes.Failed : ToolExitCodes.NoResult;
    }
}
