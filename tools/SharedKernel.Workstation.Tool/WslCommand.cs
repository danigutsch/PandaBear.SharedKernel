using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation wsl</c> commands.</summary>
internal static class WslCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, ToolHost host) => new("wsl", "Settings and health of the WSL distribution that runs the command.")
    {
        SudoStepCommand.Create(
            new Command("conf", "Set the declared keys of /etc/wsl.conf and keep every other line."),
            workingDirectory,
            host.Workstation,
            static steps => steps.WslConf()),
        SudoStepCommand.Create(
            new Command("journal", "Give systemd-journald the declared limits."),
            workingDirectory,
            host.Workstation,
            static steps => steps.WslJournal()),
        CreateHealth(workingDirectory, host),
    };

    private static Command CreateHealth(string workingDirectory, ToolHost host)
    {
        var workstation = host.Workstation;
        RootOption root = new(workingDirectory);
        Option<bool> notify = new("--notify")
        {
            Description = "Send the problems to the address and with the secret of the JSON document on standard input, which is read also when there is no problem.",
        };
        Command command = new("health", "Report the declared conditions that the distribution does not meet. Changes nothing.") { root, notify };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (output, error) =>
        {
            WorkstationCommandLine.RequirePlatform(workstation.IsLinux, "Linux");
            var sendsSecret = parseResult.GetValue(notify);

            // WHY: The configuration can name the address that gets the secret, so its check comes before the secret is read.
            var configuration = await WorkstationCommandLine.Configuration(
                root.GetExistingDirectory(parseResult), skipsAccessCheck: false, cancellationToken).ConfigureAwait(false);
            var declaration = WorkstationCommandLine.Required(configuration.Wsl, "wsl");
            WslHealthCheck check = new(declaration, workstation.Observer) { SystemRoot = workstation.SystemRoot };
            var notifier = sendsSecret ? await Notifier(declaration, host, cancellationToken).ConfigureAwait(false) : null;
            var problems = await check.Run(cancellationToken).ConfigureAwait(false);
            if (problems.Count == 0)
            {
                await WorkstationCommandLine.WriteLines(output, "wsl-health: no problem").ConfigureAwait(false);
                return ToolExitCodes.Success;
            }

            foreach (var problem in problems)
            {
                await WorkstationCommandLine.WriteLines(output, $"wsl-health: {problem}").ConfigureAwait(false);
            }

            await Send(notifier, problems, error, cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Failed;
        }).ConfigureAwait(false));
        return command;
    }

    private static async Task<HttpNotifier> Notifier(WslDeclaration declaration, ToolHost host, CancellationToken cancellationToken)
    {
        var health = declaration.Health ?? new WslHealthDeclaration();
        var recipient = await ProtectedInput.Read(host.OpenInput, host.InputLimit, json => NotificationRecipient.ParseDocument(json, health.NotifyAddress, health.NotifyUser, "wsl.health.notifyAddress"), cancellationToken).ConfigureAwait(false);
        return new HttpNotifier(recipient, host.NotificationHandler);
    }

    private static async Task Send(HttpNotifier? notifier, IReadOnlyList<string> problems, TextWriter error, CancellationToken cancellationToken)
    {
        if (notifier is null)
        {
            return;
        }

        try
        {
            await notifier.Send(problems, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            // WHY: The problems themselves are known and decide the exit code.
            await WorkstationCommandLine.WriteLines(error, exception.Message).ConfigureAwait(false);
        }
    }
}
