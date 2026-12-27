using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Backups.Tool;

var configuration = new InvocationConfiguration
{
    // WHY: After Ctrl+C or SIGTERM, a restore proof stops restic and removes the restored files. The 2-second default could exit before that.
    ProcessTerminationTimeout = TimeSpan.FromSeconds(20),
};

return await BackupsCommandLine
    .Create(Environment.CurrentDirectory, BackupsHost.Current())
    .Parse(args)
    .InvokeUntilTerminated(configuration, CancellationToken.None)
    .ConfigureAwait(false);
