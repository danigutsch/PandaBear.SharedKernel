using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.DevContainers;
using SharedKernel.RepoConfig.Tool;

var invocation = new RepoConfigCommandLine(Environment.CurrentDirectory).Create().Parse(args);
if (string.Equals(invocation.CommandResult.Command.Name, IsolatedPodmanCommand.Name, StringComparison.Ordinal))
{
    // WHY: Allow the bounded child shutdown and its two-minute private-engine cleanup after a signal.
    var configuration = new InvocationConfiguration { ProcessTerminationTimeout = TimeSpan.FromMinutes(3) };
    return await invocation.InvokeUntilTerminated(configuration, CancellationToken.None).ConfigureAwait(false);
}

if (string.Equals(invocation.CommandResult.Command.Name, ResourceBudgetCommandLine.Name, StringComparison.Ordinal))
{
    var configuration = new InvocationConfiguration
    {
        ProcessTerminationTimeout = invocation.GetValue<bool>(ResourceBudgetCommandLine.CleanupOptionName)
            ? ResourceBudgetRun.CooperativeCleanupTimeout : TimeSpan.FromSeconds(10),
    };
    return await invocation.InvokeUntilTerminated(configuration, CancellationToken.None).ConfigureAwait(false);
}

return await invocation.InvokeAsync().ConfigureAwait(false);
