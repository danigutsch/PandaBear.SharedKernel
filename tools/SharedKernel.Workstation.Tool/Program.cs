using System.CommandLine;
using SharedKernel.Workstation.Tool;

var configuration = new InvocationConfiguration
{
    // WHY: After Ctrl+C or SIGTERM, an elevated command stops its program and makes sudo forget its credentials. The 2-second default could
    // exit before that and leave the credentials cached.
    ProcessTerminationTimeout = TimeSpan.FromSeconds(20),
};

return await WorkstationCommandLine
    .Create(Environment.CurrentDirectory, WorkstationHost.Current())
    .Parse(args)
    .InvokeAsync(configuration)
    .ConfigureAwait(false);
