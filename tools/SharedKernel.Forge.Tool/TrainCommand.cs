using System.CommandLine;
using System.Globalization;

namespace SharedKernel.Forge.Tool;

/// <summary>The <c>train</c> command: lands the open pull requests, or one of them.</summary>
internal sealed class TrainCommand
{
    private readonly ForgeToolServices _services;
    private readonly ForgeTarget _target;
    private readonly Timing _timing = new();
    private readonly Argument<long?> _number = new("number") { Description = "Land only this pull request, now, and do not start a train.", Arity = ArgumentArity.ZeroOrOne };
    private readonly Option<bool> _watch = new("--watch") { Description = "Keep running until --hours have passed after the queue is clear, to take the next pull request." };
    private readonly Option<bool> _detach = new("--detach") { Description = "Run the train in a session of its own, so it outlives this shell, and write its lines to the log beside the lock." };
    private readonly Option<string?> _log = new("--log") { Description = "Append the lines of the train to this file and not to standard output.", HelpName = "path" };
    private readonly Option<bool> _ignoreChecks = new("--ignore-checks") { Description = "With a number: land the pull request although its checks have not succeeded. A conflict is never overridden." };

    private TrainCommand(string workingDirectory, ForgeToolServices services)
    {
        _services = services;
        _target = new ForgeTarget(workingDirectory);
    }

    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, ForgeToolServices services) => new TrainCommand(workingDirectory, services).Build();

    private Command Build()
    {
        _number.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<long?>() is <= 0)
            {
                result.AddError("The pull request number must be above 0.");
            }
        });
        var command = new Command("train", "Land the open pull requests: one per round, behind branches as a batch candidate that one round of checks judges or re-synced one at a time by a local signed rebase. One train runs per clone; a second invocation reports on the running one. A preview unless --force is given.")
        {
            _number, _watch, _detach, _log, _ignoreChecks, _timing.Hours, _timing.Interval,
        };
        _target.AddTo(command);
        command.Validators.Add(result =>
        {
            if (result.GetValue(_number) is null && result.GetValue(_ignoreChecks))
            {
                result.AddError("--ignore-checks needs the number of one pull request.");
            }

            if (result.GetValue(_detach) && (result.GetValue(_number) is not null || !result.GetValue(_target.Force)))
            {
                result.AddError("--detach starts a train, so it needs --force and takes no pull request number.");
            }
        });
        command.SetAction(async (parseResult, cancellationToken) =>
            await CommandExecution.Execute(parseResult, async () => await Run(parseResult, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        return command;
    }

    private async Task<bool> Run(ParseResult parseResult, CancellationToken cancellationToken)
    {
        var root = _target.Root.GetExistingDirectory(parseResult);
        var policy = await TrainPolicyFile.Read(root, cancellationToken).ConfigureAwait(false);
        var destination = await _target.Resolve(parseResult, _services, root, policy, cancellationToken).ConfigureAwait(false);
        using var forge = destination.CreateForge(_services);
        var train = new MergeTrain(forge, root, policy);
        var output = parseResult.InvocationConfiguration.Output;
        CommandExecution.Reporter(output)(destination.Summary);
        var force = parseResult.GetValue(_target.Force);
        if (parseResult.GetValue(_number) is { } single)
        {
            return await train.LandOne(single, parseResult.GetValue(_ignoreChecks), force, CommandExecution.Reporter(output), cancellationToken).ConfigureAwait(false);
        }

        if (!force)
        {
            foreach (var line in await train.Preview(cancellationToken).ConfigureAwait(false))
            {
                CommandExecution.Reporter(output)(line);
            }

            CommandExecution.Reporter(output)("Preview only; nothing was merged, rebased or pushed. Pass --force to run the train.");
            return true;
        }

        // WHY: a second invocation is answered here and never detached, because its answer says whether this worktree holds a pull request up.
        if (parseResult.GetValue(_detach) && !await train.IsRunning(cancellationToken).ConfigureAwait(false))
        {
            var logPath = await train.LogPath(cancellationToken).ConfigureAwait(false);
            var processId = _services.StartDetached(DetachedArguments(parseResult, root, logPath), root);
            CommandExecution.Reporter(output)(string.Create(CultureInfo.InvariantCulture, $"train started as process {processId}; it outlives this shell. Log: {logPath}"));
            return true;
        }

        using var file = parseResult.GetValue(_log) is { } path ? new StreamWriter(Path.GetFullPath(path, root), append: true) : null;
        var result = await train.Run(_timing.Read(parseResult, parseResult.GetValue(_watch)), CommandExecution.Reporter(file ?? output, _services.Time), cancellationToken).ConfigureAwait(false);
        return result.Succeeded;
    }

    // The same train in the foreground of its own session: no --detach, and a log in place of standard output. The forge and
    // the repository are passed on only as they were given, so the train reads the rest, and its token, as this command did.
    private List<string> DetachedArguments(ParseResult parseResult, string root, string logPath)
    {
        List<string> arguments = ["train", "--force"];
        if (parseResult.GetValue(_target.Forgejo) is { } forgejo)
        {
            arguments.AddRange(["--forgejo", forgejo.ToString()]);
        }

        if (parseResult.GetValue(_target.Repository) is { } repository)
        {
            arguments.AddRange(["--repository", repository]);
        }

        arguments.AddRange(
        [
            "--root", root,
            "--hours", parseResult.GetValue(_timing.Hours).ToString(CultureInfo.InvariantCulture),
            "--interval", parseResult.GetValue(_timing.Interval).ToString(CultureInfo.InvariantCulture),
            "--log", logPath,
        ]);
        if (parseResult.GetValue(_watch))
        {
            arguments.Add("--watch");
        }

        return arguments;
    }
}
