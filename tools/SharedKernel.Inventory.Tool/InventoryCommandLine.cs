using System.CommandLine;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Sops;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.IO;
using ResultError = SharedKernel.Results.ResultError;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only inventory command tree.</summary>
internal static class InventoryCommandLine
{
    private const int MaxSiteBytes = 1024 * 1024;
    private static readonly UTF8Encoding SiteEncoding = new(false, true);

    /// <summary>Creates commands that read the operator-supplied site file.</summary>
    internal static RootCommand Create()
    {
        var site = new Option<string>("--site") { Required = true, Description = "Path to a versioned site YAML file." };
        var connection = new Option<string>("--connection-network") { Description = "Use addresses on this network for Ansible connections." };
        var document = new Option<string>("--document") { Description = "Render the named private group_vars or .chezmoidata document." };
        var validate = new Command("validate", "Check the site schema, references and hardware requirements.") { site };
        var checkSecrets = new Command("check-secrets", "Check the declared encrypted files and their complete recipient sets.") { site };
        var list = new Command("list-documents", "List declared native variable documents in ordinal order.") { site };
        var render = new Command("render", "Write the Ansible host inventory or a declared variable document to standard output.") { site, connection, document };
        list.SetAction((parsed, token) => Execute(parsed, parsed.GetRequiredValue(site), null, null, token));
        validate.SetAction((parsed, token) => Execute(parsed, parsed.GetRequiredValue(site), null, null, token));
        checkSecrets.SetAction((parsed, token) => Execute(parsed, parsed.GetRequiredValue(site), null, null, token));
        render.SetAction((parsed, token) => Execute(parsed, parsed.GetRequiredValue(site), parsed.GetValue(connection), parsed.GetValue(document), token));
        var root = new RootCommand("Validate and render infrastructure inventories.") { validate, render, checkSecrets, list };
        root.Directives.Add(new DiagramDirective());
        return root;
    }

    private static async Task<int> Execute(ParseResult parsed, string path, string? network, string? document, CancellationToken token)
    {
        var error = parsed.InvocationConfiguration.Error;
        string yaml;
        try
        {
            var bytes = await BoundedReader.ReadFile(path, MaxSiteBytes, token).ConfigureAwait(false);
            if (bytes is null)
            {
                await error.WriteLineAsync("The site file exceeds the 1 MiB limit.".AsMemory(), token).ConfigureAwait(false);
                return 1;
            }

            var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
            yaml = SiteEncoding.GetString(bytes, offset, bytes.Length - offset);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            await error.WriteLineAsync("The site file cannot be read as UTF-8.".AsMemory(), token).ConfigureAwait(false);
            return 1;
        }

        var inventory = InventoryYamlReader.Read(yaml);
        if (inventory.TryGetError(out var invalid))
        {
            return Report(error, invalid);
        }

        if (parsed.CommandResult.Command.Name == "list-documents")
        {
            foreach (var destination in inventory.Value.VariableDocuments.Keys.Order(StringComparer.Ordinal))
            {
                await parsed.InvocationConfiguration.Output.WriteLineAsync(destination.AsMemory(), token).ConfigureAwait(false);
            }

            return 0;
        }

        if (parsed.CommandResult.Command.Name == "check-secrets")
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            var result = await InventorySecretVerifier.Verify(inventory.Value, directory, token).ConfigureAwait(false);
            return result.TryGetError(out var invalidFiles) ? Report(error, invalidFiles) : 0;
        }

        if (parsed.CommandResult.Command.Name == "render")
        {
            if (document is not null && network is not null)
            {
                await error.WriteLineAsync("Use --connection-network only for a host inventory.".AsMemory(), token).ConfigureAwait(false);
                return 1;
            }

            var artifact = document is null
                ? AnsibleInventoryRenderer.Render(inventory.Value, network)
                : InventoryVariableRenderer.Render(inventory.Value, document);
            if (artifact.TryGetError(out var projectionError))
            {
                return Report(error, projectionError);
            }

            await parsed.InvocationConfiguration.Output.WriteAsync(artifact.Value.AsMemory(), token).ConfigureAwait(false);
        }

        return 0;
    }

    private static int Report(TextWriter writer, ResultError error)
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
