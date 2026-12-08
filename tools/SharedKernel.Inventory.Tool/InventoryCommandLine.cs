using System.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Sops;
using SharedKernel.InfrastructureInventory.Yaml;
using ResultError = SharedKernel.Results.ResultError;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only inventory command tree.</summary>
internal static class InventoryCommandLine
{
    /// <summary>Creates commands that read the operator-supplied site file.</summary>
    internal static RootCommand Create()
    {
        var site = new Option<string>("--site") { Required = true, Description = "Path to a versioned site YAML file." };
        var connection = new Option<string>("--connection-network") { Description = "Use addresses on this network for Ansible connections." };
        var validate = new Command("validate", "Check the site schema, references and hardware requirements.") { site };
        var checkSecrets = new Command("check-secrets", "Check the declared encrypted files and their complete recipient sets.") { site };
        var render = new Command("render", "Write an Ansible inventory to standard output.") { site, connection };
        validate.SetAction((parsed, token) => Execute(parsed, parsed.GetRequiredValue(site), null, token));
        checkSecrets.SetAction((parsed, token) => Execute(parsed, parsed.GetRequiredValue(site), null, token));
        render.SetAction((parsed, token) => Execute(parsed, parsed.GetRequiredValue(site), parsed.GetValue(connection), token));
        var root = new RootCommand("Validate and render infrastructure inventories.") { validate, render, checkSecrets, HostCommandLine.Create() };
        root.Directives.Add(new DiagramDirective());
        return root;
    }

    private static async Task<int> Execute(ParseResult parsed, string path, string? network, CancellationToken token)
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
            return result.TryGetError(out var invalidFiles) ? Report(error, invalidFiles) : 0;
        }

        if (parsed.CommandResult.Command.Name == "render")
        {
            var artifact = AnsibleInventoryRenderer.Render(inventory.Value, network);
            if (artifact.TryGetError(out var projectionError))
            {
                return Report(error, projectionError);
            }

            await parsed.InvocationConfiguration.Output.WriteAsync(artifact.Value.AsMemory(), token).ConfigureAwait(false);
        }

        return 0;
    }

    /// <summary>Writes field diagnostics and returns the CLI error code.</summary>
    internal static int Report(TextWriter writer, ResultError error)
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

        return 1;
    }
}
