using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only <c>app-config</c> commands.</summary>
internal static class AppConfigCommandLine
{
    /// <summary>Creates <c>app-config plan</c> and <c>app-config verify</c>.</summary>
    public static Command Create()
    {
        var root = new Command("app-config", "Compare the desired configuration of an app with its live configuration, along declared paths or as whole documents. Both commands read files only and print no configuration value.");
        root.Subcommands.Add(Verb("plan", "Print the comparison as JSON and exit 0, so that a caller can decide what to apply.", false));
        root.Subcommands.Add(Verb("verify", "Print a line for each path and exit 1 when any path differs or is missing on either side.", true));
        return root;
    }

    private static Command Verb(string name, string description, bool verify)
    {
        var desired = new Option<string>("--desired") { Required = true, Description = "JSON file with the desired configuration." };
        var current = new Option<string>("--current") { Required = true, Description = "JSON file with the live configuration." };
        var paths = new Option<string>("--paths") { Description = "JSON file with a list of paths to compare, each a list of names and whole numbers. Without it the whole documents are compared." };
        var command = new Command(name, description) { desired, current, paths };
        command.SetAction(async (parsed, ct) => await AppConfigOperator.Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(desired), parsed.GetRequiredValue(current), parsed.GetValue(paths), verify, ct).ConfigureAwait(false));
        return command;
    }
}
