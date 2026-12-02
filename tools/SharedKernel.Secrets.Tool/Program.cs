using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tool;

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
