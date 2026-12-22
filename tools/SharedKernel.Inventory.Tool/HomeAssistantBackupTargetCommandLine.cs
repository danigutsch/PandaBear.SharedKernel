using System.CommandLine;
using SharedKernel.CommandLine;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Registers the backup target commands, which decide from an evidence file because the supervisor that owns the mounts is not reachable through the core API.</summary>
internal static class HomeAssistantBackupTargetCommandLine
{
    /// <summary>Builds the <c>backup-target</c> group with its three read-only verbs.</summary>
    public static Command Create(HomeAssistantAppliance appliance)
    {
        var group = new Command("backup-target", "Compare the declared backup mount with the supervisor's mount listing that you supply. Reads files only.");
        var live = new Option<string>("--live") { Required = true, Description = "The JSON that the supervisor's GET /mounts answered, saved by whoever can reach the supervisor." };
        DeclaredStateCommand.Add(group, "Private versioned site declaration with the backupTarget section.",
        [
            new("plan", "Report what would make the mount true, without failing."),
            new("verify", "Fail when the mount is missing, different or not the default backup location."),
            new("confirm", "Fail unless the mount is in step and its state is active, as it must be after an apply."),
        ], async (args, verb, site, ct) => await appliance.Run(args.InvocationConfiguration, site, static declared => declared.BackupTarget is not null,
            "The backup target could not be compared.", async (context, token) => await Execute(context, verb, args.GetRequiredValue(live), token).ConfigureAwait(false), ct).ConfigureAwait(false),
            (_, command) => command.Options.Add(live));

        return group;
    }

    private static string Describe(string verb) => verb switch
    {
        "plan" => "Report what would make the mount true, without failing.",
        "verify" => "Fail when the mount is missing, different or not the default backup location.",
        _ => "Fail unless the mount is in step and its state is active, as it must be after an apply."
    };

    /// <exception cref="InvalidDataException">The evidence is oversized or is not a mount listing.</exception>
    private static async Task<int> Execute(HomeAssistantContext context, string verb, string path, CancellationToken ct)
    {
        var target = context.Site.BackupTarget ?? throw new InvalidDataException("No backup target is declared.");
        var bytes = await BoundedReader.ReadFile(path, 1_048_576, ct).ConfigureAwait(false) ?? throw new InvalidDataException("The mount listing exceeds the input limit.");
        var live = JsonNode.Parse(bytes) as JsonObject ?? throw new InvalidDataException("The mount listing is not an object.");
        var desired = target.Desired();
        var actions = HomeAssistantBackupTargetPlanner.Plan(live, desired);
        foreach (var action in actions)
        {
            await context.Output.WriteLineAsync($"{action}: {target.Name} -> {target.Server}:{target.Path}".AsMemory(), ct).ConfigureAwait(false);
        }

        await context.Output.WriteLineAsync((actions.Count == 0 ? "No changes." : $"{actions.Count} change(s) pending.").AsMemory(), ct).ConfigureAwait(false);
        if (verb == "plan")
        {
            return 0;
        }

        var state = HomeAssistantBackupTargetPlanner.State(live, target.Name);
        if (verb == "confirm" && actions.Count == 0 && state != "active")
        {
            // WHY: A declared but dead backup target is worse than none: the appliance reports a backup mount and writes nowhere.
            await context.Output.WriteLineAsync($"mount state: {(state is { Length: > 0 and <= 32 } && state.All(char.IsAsciiLetterOrDigit) ? state : "unknown")}; it must be active.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        return actions.Count == 0 ? 0 : 1;
    }
}
