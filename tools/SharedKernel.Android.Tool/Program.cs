using System.CommandLine;
using SharedKernel.Android.Tool;
using SharedKernel.CommandLine;

var configuration = new InvocationConfiguration
{
    // WHY: After Ctrl+C or SIGTERM, a package change records what the phone did, and adb removes a staged file. The 2-second default could exit before that.
    ProcessTerminationTimeout = TimeSpan.FromSeconds(20),
};

return await new PhoneCommandLine()
    .Create(Environment.CurrentDirectory)
    .Parse(args)
    .InvokeUntilTerminated(configuration, CancellationToken.None)
    .ConfigureAwait(false);
