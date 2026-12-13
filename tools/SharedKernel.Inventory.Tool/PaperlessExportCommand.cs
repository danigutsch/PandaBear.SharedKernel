using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes independent inspection of an operator-supplied native export before import.</summary>
internal static class PaperlessExportCommand
{
    /// <summary>Creates a read-only audit of a native export recovered into an operator-controlled directory.</summary>
    internal static Command Create()
    {
        var site = new SiteOption("Versioned site YAML file.");
        var service = new Option<string>("--service") { Required = true, Description = "Selected Paperless service." };
        var directory = new Option<string>("--directory") { Required = true, Description = "Operator-controlled native export directory." };
        var manifest = new Option<string>("--manifest-sha256") { Required = true, Description = "Independently retained SHA-256 of manifest.json." };
        var metadata = new Option<string>("--metadata-sha256") { Required = true, Description = "Independently retained SHA-256 of metadata.json." };
        var count = new Option<int>("--expected-count") { Required = true, Description = "Independently retained number of document records." };
        var command = new Command("verify-export", "Verify a recovered native export and every original against source evidence.") { site, service, directory, manifest, metadata, count };
        command.SetAction(async (parsed, ct) =>
        {
            var loaded = await InventoryYamlReader.ReadFile(parsed.GetRequiredValue(site), ct).ConfigureAwait(false);
            if (loaded.TryGetError(out var invalid))
            {
                return InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, invalid);
            }

            var archive = loaded.Value.Services.OfType<PaperlessService>().SingleOrDefault(item => item.Id == parsed.GetRequiredValue(service));
            if (archive is null)
            {
                await parsed.InvocationConfiguration.Error.WriteLineAsync("Select a declared Paperless archive.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            var result = await PaperlessExportAudit.Check(parsed.GetRequiredValue(directory), archive.Library.Readback, parsed.GetRequiredValue(manifest),
                parsed.GetRequiredValue(metadata), parsed.GetRequiredValue(count), ct).ConfigureAwait(false);
            if (result.TryGetError(out var error))
            {
                return InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, error);
            }

            await parsed.InvocationConfiguration.Output.WriteLineAsync("Native export version, document count, originals and archived files verified.".AsMemory(), ct).ConfigureAwait(false);
            return 0;
        });
        return command;
    }
}
