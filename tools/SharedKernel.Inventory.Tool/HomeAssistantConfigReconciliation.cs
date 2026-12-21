using System.Text;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, verifies and delivers the declared configuration: the appliance's own check comes first, and a failed check blocks everything that would restart it.</summary>
internal sealed class HomeAssistantConfigReconciliation(HomeAssistantContext context)
{
    /// <summary>Asks the appliance to validate the configuration it holds and reports the verdict without changing anything.</summary>
    /// <exception cref="InvalidDataException">The owner login failed or the appliance did not answer the check.</exception>
    public async Task<int> Check(CancellationToken ct)
    {
        var token = await context.Authenticate(HomeAssistantRole.Administrator, ct).ConfigureAwait(false);
        var valid = await new HomeAssistantCore(context.Http, context.Site.Origin, token).CheckConfiguration(ct).ConfigureAwait(false);
        await context.Output.WriteLineAsync((valid ? "Configuration valid." : "invalid: configuration").AsMemory(), ct).ConfigureAwait(false);
        return valid ? 0 : 1;
    }

    /// <summary>Reads the appliance and reports pending work; <c>apply</c> changes it only after the appliance has accepted the configuration it holds.</summary>
    /// <exception cref="InvalidDataException">A read or the independent readback after the change did not confirm the declaration.</exception>
    public async Task<int> Execute(string verb, string? appliance, bool restart, CancellationToken ct)
    {
        var configuration = context.Site.Configuration ?? throw new InvalidDataException("No configuration is declared.");
        var files = await HomeAssistantConfigFiles.Read(configuration.Directory, ct).ConfigureAwait(false);
        var supplied = appliance is null ? null : new UTF8Encoding(false, true).GetString(await BoundedReader.ReadFile(appliance, 1_048_576, ct).ConfigureAwait(false) ?? throw new InvalidDataException("The supplied configuration.yaml exceeds the input limit."));
        var reader = new HomeAssistantConfigReader(context, configuration, HomeAssistantConfigFiles.HttpSettings(files), HomeAssistantConfigFiles.Deliveries(files), supplied);
        try
        {
            var snapshot = await reader.Read(await context.Login(HomeAssistantRole.Administrator, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            var actions = snapshot.Actions(reader.Settings);
            await Report(snapshot, actions, ct).ConfigureAwait(false);
            if (verb != "apply")
            {
                return verb == "verify" && (actions.Count > 0 || !snapshot.Valid) ? 1 : 0;
            }

            return await Apply(snapshot, actions, reader, restart, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidDataException or ReadbackMismatchException)
        {
            // WHY: Every message of this tool is a fixed sentence and never carries text from the appliance.
            await context.Output.WriteLineAsync(ex.Message.AsMemory(), ct).ConfigureAwait(false);
            return ex is ReadbackMismatchException ? ToolExitCodes.Failed : ToolExitCodes.NoResult;
        }
    }

    private async Task<int> Apply(HomeAssistantConfigSnapshot snapshot, IReadOnlyList<string> actions, HomeAssistantConfigReader reader, bool restart, CancellationToken ct)
    {
        // WHY: The check has to pass before anything may restart the appliance: a configuration that is rejected but restarted into is an appliance that does not come back.
        if (!snapshot.Valid)
        {
            await context.Output.WriteLineAsync("Nothing was changed: Home Assistant reports an invalid configuration.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (actions.Contains(HomeAssistantConfigSnapshot.ConfigurationFile))
        {
            await context.Output.WriteLineAsync("Nothing was changed: the supplied configuration.yaml lacks the declared region, and this tool cannot write that file.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (actions.Count == 0 && !restart)
        {
            return 0;
        }

        await new HomeAssistantConfigDelivery(context, reader).Apply(snapshot, restart, ct).ConfigureAwait(false);
        await context.Output.WriteLineAsync("Configuration verified.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private async Task Report(HomeAssistantConfigSnapshot snapshot, IReadOnlyList<string> actions, CancellationToken ct)
    {
        if (!snapshot.Valid)
        {
            await context.Output.WriteLineAsync("invalid: configuration".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var action in actions)
        {
            await context.Output.WriteLineAsync(("pending: " + action).AsMemory(), ct).ConfigureAwait(false);
        }

        if (snapshot.IngressStatus is { } status)
        {
            await context.Output.WriteLineAsync(FormattableString.Invariant($"ingress: {(HomeAssistantIngress.Trusted(status) ? "trusted" : "untrusted")} ({status})").AsMemory(), ct).ConfigureAwait(false);
        }

        await context.Output.WriteLineAsync((actions.Count == 0 && snapshot.Valid ? "No changes." : $"{actions.Count} change(s) pending.").AsMemory(), ct).ConfigureAwait(false);
    }
}
