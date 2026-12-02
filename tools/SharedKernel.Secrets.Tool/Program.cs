using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>Starts the CLI or the private SOPS buffer editor selected by its exact invocation.</summary>
internal static class Program
{
    /// <summary>Runs a public secrets command or edits the file handed to this process by SOPS.</summary>
    internal static async Task<int> Main(string[] args)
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
            .InvokeAsync()
            .ConfigureAwait(false);
    }
}
