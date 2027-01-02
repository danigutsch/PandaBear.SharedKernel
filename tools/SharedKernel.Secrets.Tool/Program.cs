using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets.Review;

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

        var parseResult = new SecretsCommandLine(
                Environment.CurrentDirectory,
                PathExecutableResolver.Default,
                new SystemToolRunner(),
                Console.OpenStandardInput,
                Console.OpenStandardOutput,
                Environment.GetEnvironmentVariable,
                static () => !Console.IsInputRedirected && !Console.IsOutputRedirected,
                static () => !Console.IsInputRedirected)
            .Create()
            .Parse(args);
        return await parseResult.InvokeUntilTerminated(Configuration(parseResult), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Gives <c>run</c> the time that its program may take to end after a signal. Every other command keeps the default.</summary>
    public static InvocationConfiguration Configuration(ParseResult parseResult)
    {
        InvocationConfiguration configuration = new();
        if (parseResult.CommandResult.Command.Name == RunCommand.Name)
        {
            // WHY: A signal ends run only after its program had the grace period and its process tree was killed.
            configuration.ProcessTerminationTimeout = SystemToolRunner.AttachedGracePeriod + TimeSpan.FromSeconds(10);
        }

        return configuration;
    }
}
