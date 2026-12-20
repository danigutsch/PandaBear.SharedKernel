using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only <c>storage snapshots</c> commands.</summary>
internal static class SnapshotCommandLine
{
    /// <summary>Creates <c>snapshots plan</c> and <c>snapshots verify</c>.</summary>
    public static Command Create()
    {
        var root = new Command("snapshots", "Compare the desired periodic snapshot tasks with the live ones and report only the tasks that truly differ.");
        root.Subcommands.Add(Verb("plan", "Print the plan as JSON and exit 0.", false));
        root.Subcommands.Add(Verb("verify", "Print a line for each task and exit 1 when any task must be created or updated.", true));
        return root;
    }

    private static Command Verb(string name, string description, bool verify)
    {
        var input = new Option<string>("--input") { Required = true, Description = "JSON file with the lists 'desired' and 'live', or '-' for standard input." };
        var command = new Command(name, description) { input };
        command.SetAction(async (parsed, ct) => await SnapshotOperator.Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(input), verify, ct).ConfigureAwait(false));
        return command;
    }
}
