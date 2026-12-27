using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Workstation;
using SharedKernel.Workstation.Tool;

var configuration = new InvocationConfiguration
{
    // WHY: After Ctrl+C or SIGTERM, an elevated command stops its program and makes sudo forget its credentials. The 2-second default could
    // exit before that and leave the credentials cached. ssh-listener also gives up its running command after a time limit and restores the
    // previous state.
    ProcessTerminationTimeout = SshListenerStep.LongestCancellation,
};

return await WorkstationCommandLine
    .Create(Environment.CurrentDirectory, ToolHost.Current())
    .Parse(args)
    .InvokeUntilTerminated(configuration, CancellationToken.None)
    .ConfigureAwait(false);
