using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Packages.Tool;
using SharedKernel.Processes;

var configuration = new InvocationConfiguration
{
    // WHY: After Ctrl+C or SIGTERM, apply stops the installer, restores the configuration of Nix, and makes sudo forget its credentials.
    // The 2-second default could exit before that and leave the credentials cached.
    ProcessTerminationTimeout = TimeSpan.FromSeconds(20),
};

return await PackagesCommandLine
    .Create(Environment.CurrentDirectory, PathExecutableResolver.Default, new BoundedProcessRunner())
    .Parse(args)
    .InvokeUntilTerminated(configuration, CancellationToken.None)
    .ConfigureAwait(false);
