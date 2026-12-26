using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>Starts the CLI or the private SOPS buffer editor selected by its exact invocation.</summary>
internal static class Program
{
    /// <summary>Runs a public secrets command or edits the file handed to this process by SOPS.</summary>
    public static async Task<int> Main(string[] args)
    {
        if (args is [BufferEditor.Switch, var buffer])
        {
            return BufferEditor.Run(buffer, Environment.GetEnvironmentVariable("TMPDIR"), Environment.GetEnvironmentVariable("HOME"),
                !Console.IsInputRedirected && !Console.IsOutputRedirected, BrowserEdit.ReviewText);
        }

        return await SecretsCommandLine
            .Create(new SecretsEnvironment(
                Environment.CurrentDirectory,
                PathExecutableResolver.Default,
                new SystemToolRunner(),
                Console.OpenStandardInput,
                Console.OpenStandardOutput,
                Environment.GetEnvironmentVariable,
                static () => !Console.IsInputRedirected && !Console.IsOutputRedirected))
            .Parse(args)
            .InvokeAsync(new InvocationConfiguration
            {
                // WHY: A signal ends run only after its program had the grace period and its process tree was killed.
                ProcessTerminationTimeout = SystemToolRunner.AttachedGracePeriod + TimeSpan.FromSeconds(10),
            })
            .ConfigureAwait(false);
    }
}
