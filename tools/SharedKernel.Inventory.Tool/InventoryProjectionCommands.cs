using System.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Writes inventory projections to the selected command output.</summary>
internal static class InventoryProjectionCommands
{
    /// <summary>Lists declared variable documents in stable order.</summary>
    internal static async Task<int> List(TextWriter output, InfrastructureInventory.Inventory site, CancellationToken token)
    {
        foreach (var destination in site.VariableDocuments.Keys.Order(StringComparer.Ordinal))
        {
            await output.WriteLineAsync(destination.AsMemory(), token).ConfigureAwait(false);
        }

        return 0;
    }

    /// <summary>Writes either the host roster or the named consumer document.</summary>
    internal static async Task<int> Render(InvocationConfiguration invocation, InfrastructureInventory.Inventory site, string? network, string? document, CancellationToken token)
    {
        if (document is not null && network is not null)
        {
            await invocation.Error.WriteLineAsync("Use --connection-network only for a host inventory.".AsMemory(), token).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var artifact = document is null ? AnsibleInventoryRenderer.Render(site, network) : InventoryVariableRenderer.Render(site, document);
        if (artifact.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(invocation.Error, invalid);
        }

        await invocation.Output.WriteAsync(artifact.Value.AsMemory(), token).ConfigureAwait(false);
        return 0;
    }
}
