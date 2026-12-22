using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Stages the configuration of a delivery as files for the native validators, built by the delivery's own merge so that the validated bytes are the delivered bytes.</summary>
internal sealed class HomeAssistantConfigStaging(HomeAssistantContext context)
{
    // The stock file of a freshly installed appliance; the region under it is the one the delivery writes.
    private const string StockConfiguration = "# Loads default set of integrations. Do not remove.\ndefault_config:\n";

    // Two deliberately invalid inputs: the native validators must reject both for a pass to mean anything.
    private static readonly Dictionary<string, string> BrokenFiles = new(StringComparer.Ordinal) { ["recorder.yaml"] = "recorder:\n  commit_interval: not-a-number\n" };

    /// <summary>Writes the staged <c>configuration.yaml</c> and the HTTP settings object, or the two invalid fixtures for a self-test.</summary>
    /// <exception cref="InvalidDataException">The inputs cannot be merged, or the declared directory holds no files.</exception>
    public async Task<int> Execute(string? current, string configurationOutput, string httpOutput, bool selftest, CancellationToken ct)
    {
        var configuration = context.Site.Configuration ?? throw new InvalidDataException("No configuration is declared.");
        try
        {
            IReadOnlyDictionary<string, string> desired = selftest ? BrokenFiles : await HomeAssistantConfigFiles.Read(configuration.Directory, ct).ConfigureAwait(false);
            var files = selftest ? BrokenFiles : HomeAssistantConfigFiles.Deliveries(desired);
            var settings = selftest ? new JsonObject { ["use_x_forwarded_for"] = true } : HomeAssistantConfigFiles.HttpSettings(desired);
            if (files.Count == 0)
            {
                throw new InvalidDataException("No Home Assistant configuration files were supplied.");
            }

            var text = current is null ? StockConfiguration : new UTF8Encoding(false, true).GetString(await BoundedReader.ReadFile(current, 1_048_576, ct).ConfigureAwait(false) ?? throw new InvalidDataException("The supplied configuration.yaml exceeds the input limit."));
            var staged = configuration.Region.Update(text, files);
            SecureFile.WriteAllText(configurationOutput, staged ?? text, overwrite: true, ct);
            SecureFile.WriteAllText(httpOutput, settings.ToJsonString(), overwrite: true, ct);
            await context.Output.WriteLineAsync((staged is null ? "configuration.yaml: in step" : "configuration.yaml: pending").AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }
        catch (InvalidDataException ex)
        {
            // WHY: Every message of this tool is a fixed sentence and never carries text from the appliance.
            await context.Output.WriteLineAsync(ex.Message.AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }
}
