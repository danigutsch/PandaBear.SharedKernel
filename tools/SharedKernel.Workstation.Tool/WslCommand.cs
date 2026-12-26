using System.CommandLine;
using System.Text;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation wsl</c> commands.</summary>
internal static class WslCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => new("wsl", "Settings and health of the WSL distribution that runs the command.")
    {
        SudoStepCommand.Create(
            new Command("conf", "Set the declared keys of /etc/wsl.conf and keep every other line."),
            workingDirectory,
            host,
            accountCanRead: true,
            (request, privileged) => new WslConfStep(Declaration(request.Configuration), host.RuntimeDirectory, host.Observer, privileged) { SystemRoot = host.SystemRoot }),
        SudoStepCommand.Create(
            new Command("journal", "Give systemd-journald the declared limits."),
            workingDirectory,
            host,
            accountCanRead: true,
            (request, privileged) => new WslJournalStep(Declaration(request.Configuration), host.RuntimeDirectory, host.Observer, privileged) { SystemRoot = host.SystemRoot }),
        CreateHealth(workingDirectory, host),
    };

    private static WslDeclaration Declaration(WorkstationConfiguration configuration) => WorkstationCommandLine.Required(configuration.Wsl, "wsl");

    private static Command CreateHealth(string workingDirectory, WorkstationHost host)
    {
        RootOption root = new(workingDirectory);
        Option<bool> notify = new("--notify")
        {
            Description = "Send the problems to the declared address. The secret for it comes from standard input, also when there is no problem.",
        };
        Command command = new("health", "Report the declared conditions that the distribution does not meet. Changes nothing.") { root, notify };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (output, error) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            var sendsSecret = parseResult.GetValue(notify);

            // WHY: The configuration names the address that gets the secret.
            var declaration = Declaration(sendsSecret
                ? await TrustedConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false)
                : await WorkstationCommandLine.Configuration(root, parseResult, cancellationToken).ConfigureAwait(false));
            WslHealthCheck check = new(declaration, host.Observer) { SystemRoot = host.SystemRoot };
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

    private static async Task<WslHealthNotifier> Notifier(WslDeclaration declaration, WorkstationHost host, CancellationToken cancellationToken)
    {
        if (declaration.Health is not { NotifyAddress: not null } health)
        {
            throw new InvalidOperationException($"{WorkstationConfiguration.RelativePath} has no wsl.health.notifyAddress, which --notify needs.");
        }

        var secret = await ProtectedInput.Read(host, "the secret", static bytes => Encoding.UTF8.GetString(bytes), cancellationToken).ConfigureAwait(false);
        return new WslHealthNotifier(health, secret, host.NotificationHandler);
    }

    private static async Task Send(WslHealthNotifier? notifier, IReadOnlyList<string> problems, TextWriter error, CancellationToken cancellationToken)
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
