using System.CommandLine;
using System.Globalization;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Offline Syncthing restore observations.</summary>
internal static class SyncthingCommandLine
{
    /// <summary>Creates the read-only verification command.</summary>
    internal static Command Create()
    {
        var directory = new Option<string>("--config-dir") { Required = true, Description = "Restored native configuration directory." };
        var device = new Option<string>("--expect-device-id") { Required = true, Description = "Device ID already known to the paired peers." };
        var folders = new Option<string[]>("--expect-folder") { Required = true, Description = "Expected native folder ID, label or path. Repeat for each folder." };
        var verify = new Command("verify-restore", "Verify restored key material, device registration and declared folders without starting a writer.") { directory, device, folders };
        verify.SetAction(async (parsed, token) =>
        {
            var observed = await SyncthingRestore.Verify(parsed.GetRequiredValue(directory), parsed.GetRequiredValue(device), parsed.GetRequiredValue(folders), token).ConfigureAwait(false);
            if (observed.TryGetError(out var invalid))
            {
                return InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, invalid);
            }

            await parsed.InvocationConfiguration.Output.WriteLineAsync($"{{\"folders\":{observed.Value.ToString(CultureInfo.InvariantCulture)}}}".AsMemory(), token).ConfigureAwait(false);
            return 0;
        });
        return new Command("syncthing", "Observe a restored Syncthing installation.") { verify };
    }
}
