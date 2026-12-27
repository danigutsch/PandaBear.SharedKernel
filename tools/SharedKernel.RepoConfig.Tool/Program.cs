using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.RepoConfig.Tool;

var invocation = RepoConfigCommandLine.Create(new RepoConfigToolEnvironment(Environment.CurrentDirectory)).Parse(args);
if (string.Equals(invocation.CommandResult.Command.Name, RepoConfigCommandLine.IsolatedPodmanCommandName, StringComparison.Ordinal))
{
    // WHY: Allow the bounded child shutdown and its two-minute private-engine cleanup after a signal.
    var configuration = new InvocationConfiguration { ProcessTerminationTimeout = TimeSpan.FromMinutes(3) };
    return await invocation.InvokeUntilTerminated(configuration, CancellationToken.None).ConfigureAwait(false);
}

if (string.Equals(invocation.CommandResult.Command.Name, ResourceBudgetCommandLine.Name, StringComparison.Ordinal))
{
    var configuration = new InvocationConfiguration
    {
        ProcessTerminationTimeout = invocation.GetValue<bool>(ResourceBudgetPodmanAbort.OptionName)
            ? ResourceBudgetPodmanAbort.ProcessTerminationTimeout : TimeSpan.FromSeconds(10),
    };
    return await invocation.InvokeUntilTerminated(configuration, CancellationToken.None).ConfigureAwait(false);
}

return await invocation.InvokeAsync().ConfigureAwait(false);
