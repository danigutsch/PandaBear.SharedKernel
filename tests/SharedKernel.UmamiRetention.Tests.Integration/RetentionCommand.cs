using System.CommandLine;
using SharedKernel.UmamiRetention.Tool;

namespace SharedKernel.UmamiRetention.Tests.Integration;

/// <summary>Runs the tool in process with an environment of the test's own.</summary>
internal static class RetentionCommand
{
    /// <summary>Runs the tool with <paramref name="connectionString"/> as the only environment variable that is set.</summary>
    public static async Task<CommandRun> Run(string? connectionString, TimeProvider clock, params string[] arguments)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await UmamiRetentionCommandLine
            .Create(name => name == UmamiRetentionCommandLine.ConnectionStringVariable ? connectionString : null, clock)
            .Parse(arguments)
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
