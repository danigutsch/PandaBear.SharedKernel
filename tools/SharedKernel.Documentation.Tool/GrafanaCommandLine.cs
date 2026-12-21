using System.CommandLine;

namespace SharedKernel.Documentation.Tool;

/// <summary>Builds the <c>grafana</c> command group of the <c>docs</c> tool.</summary>
internal static class GrafanaCommandLine
{
    /// <summary>Creates the <c>grafana</c> command with its <c>check</c> and <c>verify</c> subcommands.</summary>
    public static Command Create(string rootPath)
    {
        var grafana = new Command("grafana", "Checks and verifies Grafana dashboards.");
        grafana.Subcommands.Add(CreateCheckCommand(rootPath));
        grafana.Subcommands.Add(CreateVerifyCommand(rootPath));
        return grafana;
    }

    private static Command CreateCheckCommand(string rootPath)
    {
        var command = new Command("check", "Check the static contract of dashboard files: purpose panel, descriptions, units, queries and unique panel IDs.");
        var folders = new Option<string[]>("--dashboards")
        {
            Description = "A dashboard folder, relative to the current directory. Repeat the option for more folders.",
            HelpName = "path",
            Required = true,
            AllowMultipleArgumentsPerToken = true,
        };
        command.Options.Add(folders);
        command.SetAction(parseResult => GrafanaDashboardActions.Check(parseResult, rootPath, parseResult.GetRequiredValue(folders)));
        return command;
    }

    private static Command CreateVerifyCommand(string rootPath)
    {
        var command = new Command(
            "verify",
            "Run the panel queries of the file-provisioned dashboards of a running Grafana through its datasource proxy. "
            + "Basic credentials come from GRAFANA_USER and GRAFANA_PASSWORD and are sent only over https or to a loopback address.");
        var url = new Option<string>("--url") { Description = "The Grafana base address, http or https.", HelpName = "url", Required = true };
        var uid = new Option<string?>("--dashboard") { Description = "Verify only the dashboard with this UID.", HelpName = "uid" };
        var folders = new Option<string[]>("--dashboards")
        {
            Description = "A checked-in dashboard folder whose panel targets the provisioned dashboards must equal. Repeat for more folders.",
            HelpName = "path",
            AllowMultipleArgumentsPerToken = true,
        };
        command.Options.Add(url);
        command.Options.Add(uid);
        command.Options.Add(folders);
        command.SetAction(async (parseResult, cancellationToken) => await GrafanaDashboardActions.Verify(
            parseResult, rootPath, parseResult.GetRequiredValue(url), parseResult.GetValue(uid), parseResult.GetValue(folders) ?? [], cancellationToken).ConfigureAwait(false));
        return command;
    }
}
