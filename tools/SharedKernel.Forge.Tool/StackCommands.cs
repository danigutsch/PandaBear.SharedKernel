using System.CommandLine;
using System.Text.RegularExpressions;

namespace SharedKernel.Forge.Tool;

/// <summary>The <c>stack</c> commands: view, submit, restack and land a chain of pull requests.</summary>
internal static partial class StackCommands
{
    /// <summary>Creates the <c>stack</c> command with its subcommands.</summary>
    public static Command Create(string workingDirectory, ForgeToolServices services) =>
        new("stack", "Work with a stack: pull requests in a chain, the lowest onto the trunk and each other onto the branch of the one below it.")
        {
            View(workingDirectory, services),
            Submit(workingDirectory, services),
            Restack(workingDirectory, services),
            Land(workingDirectory, services),
        };

    private static Argument<long> Top()
    {
        var top = new Argument<long>("top") { Description = "The number of the highest pull request of the stack." };
        top.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<long>() <= 0)
            {
                result.AddError("The pull request number must be above 0.");
            }
        });
        return top;
    }

    private static Command View(string workingDirectory, ForgeToolServices services)
    {
        var target = new ForgeTarget(workingDirectory);
        var top = Top();
        var command = new Command("view", "Show the stack that ends at a pull request, bottom first, with the checks, the distance to its base and whether it merges.") { top };
        command.Options.Add(target.Forgejo);
        command.Options.Add(target.Repository);
        command.Options.Add(target.Root);
        command.SetAction(async (parseResult, cancellationToken) => await Run(parseResult, target, services, async (stack, say) =>
        {
            foreach (var line in await stack.View(parseResult.GetRequiredValue(top), cancellationToken).ConfigureAwait(false))
            {
                say(line);
            }

            return true;
        }, cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static Command Submit(string workingDirectory, ForgeToolServices services)
    {
        var target = new ForgeTarget(workingDirectory);
        var branches = new Argument<string[]>("branches") { Description = "The local branches of the stack, bottom first.", Arity = ArgumentArity.OneOrMore };
        branches.Validators.Add(static result =>
        {
            if ((result.GetValueOrDefault<string[]>() ?? []).Any(static branch => !BranchName().IsMatch(branch) || branch.Contains("..", StringComparison.Ordinal)))
            {
                result.AddError("A branch name holds ASCII letters, digits, '-', '_', '.' and '/', and starts with a letter or a digit.");
            }
        });
        var command = new Command("submit", "Push the branches of a stack in one atomic push and open a pull request for each branch that has none, the first onto the trunk and each other onto the branch before it. A preview unless --force is given.") { branches };
        target.AddTo(command);
        command.SetAction(async (parseResult, cancellationToken) => await Run(parseResult, target, services, async (stack, say) =>
            await stack.Submit(parseResult.GetRequiredValue(branches), parseResult.GetValue(target.Force), say, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static Command Restack(string workingDirectory, ForgeToolServices services)
    {
        var target = new ForgeTarget(workingDirectory);
        var top = Top();
        var oldBase = new Option<string?>("--old-base") { Description = "Full object ID of the commit that the lowest layer was built on, when the trunk no longer contains it, such as the tip of a parent that landed as a squash.", HelpName = "object-id" };
        oldBase.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string?>() is { } value && !ObjectId().IsMatch(value))
            {
                result.AddError("--old-base requires a full Git object ID.");
            }
        });
        var command = new Command("restack", "Rebase every layer of a stack onto the trunk and onto each other, signed with the key of the account, and push all branches in one atomic push. After a part of the stack landed, this brings the rest onto the trunk. A preview unless --force is given.") { top, oldBase };
        target.AddTo(command);
        command.SetAction(async (parseResult, cancellationToken) => await Run(parseResult, target, services, async (stack, say) =>
            await stack.Restack(parseResult.GetRequiredValue(top), parseResult.GetValue(oldBase), parseResult.GetValue(target.Force), say, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static Command Land(string workingDirectory, ForgeToolServices services)
    {
        var target = new ForgeTarget(workingDirectory);
        var timing = new Timing();
        var top = Top();
        var command = new Command("land", "Land a whole stack with one round of checks: the trunk plus one merge commit per layer becomes a candidate pull request, and when its checks succeed it lands and every layer is closed. No layer is rebased. A preview unless --force is given.") { top, timing.Hours, timing.Interval };
        target.AddTo(command);
        command.SetAction(async (parseResult, cancellationToken) => await Run(parseResult, target, services, async (stack, say) =>
            await stack.Land(parseResult.GetRequiredValue(top), timing.Read(parseResult, watch: false), parseResult.GetValue(target.Force), say, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(ParseResult parseResult, ForgeTarget target, ForgeToolServices services, Func<StackedPullRequests, Action<string>, Task<bool>> action, CancellationToken cancellationToken) =>
        await CommandExecution.Execute(
            parseResult,
            async () =>
            {
                var root = target.Root.GetExistingDirectory(parseResult);
                var policy = await TrainPolicyFile.Read(root, cancellationToken).ConfigureAwait(false);
                var destination = await target.Resolve(parseResult, services, root, policy, cancellationToken).ConfigureAwait(false);
                using var forge = destination.CreateForge(services);
                var say = CommandExecution.Reporter(parseResult.InvocationConfiguration.Output);
                say(destination.Summary);
                return await action(new StackedPullRequests(forge, root, policy), say).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._/-]{0,199}\z", RegexOptions.CultureInvariant)]
    private static partial Regex BranchName();

    [GeneratedRegex(@"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectId();
}
