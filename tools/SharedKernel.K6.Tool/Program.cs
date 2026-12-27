using System.Collections;
using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.K6.Tool;
using SharedKernel.LoadTesting;
using SharedKernel.LoadTesting.K6;
using SharedKernel.Processes;

var configuration = new InvocationConfiguration
{
    // WHY: After Ctrl+C or SIGTERM, stopping k6, removing its container, and stopping the host can take up to 17 seconds.
    // The 2-second default would exit before that cleanup finishes.
    ProcessTerminationTimeout = TimeSpan.FromSeconds(20),
};

var environment = new Dictionary<string, string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
{
    if (variable.Key is string name && variable.Value is string value)
    {
        environment[name] = value;
    }
}

using var healthCheckHandler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false };
var runner = new LoadTestRunner(new K6LoadGenerator(new SystemProcessRunner()), PathExecutableResolver.Default, healthCheckHandler);

return await K6CommandLine
    .Create(Environment.CurrentDirectory, environment, runner)
    .Parse(args)
    .InvokeUntilTerminated(configuration, CancellationToken.None)
    .ConfigureAwait(false);
