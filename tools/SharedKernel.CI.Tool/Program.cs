using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.CI;
using SharedKernel.CI.Tool;

// WHY: A cancelled run stops its services before it exits, and the real one needs about ten seconds to remove its container, but
// System.CommandLine ends the process two seconds after a signal unless it is told otherwise. Ninety seconds cover the default
// stop timeout of a service (60), the kill of the running test process, the draining of the logs, and the evidence.
// ponytail: one fixed budget for every command, and System.CommandLine swallows a second signal, so a stuck cleanup holds the
// terminal for that long. A service that needs longer is left to finish alone, as it was before, and its closed input still
// tells it to stop. Derive the budget from the services' stopTimeoutSeconds if that ever matters.
var configuration = new InvocationConfiguration { ProcessTerminationTimeout = TimeSpan.FromSeconds(90) };
return await RepositoryCommandLine.Create(Environment.CurrentDirectory, CiServices.CreateDefault() with { UserAgent = ToolUserAgent.Create("sharedkernel-ci", typeof(RepositoryCommandLine).Assembly) })
    .Parse(args)
    .InvokeUntilTerminated(configuration, CancellationToken.None)
    .ConfigureAwait(false);
