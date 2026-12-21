using System.CommandLine;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Runs the recovery command line in process and returns what it wrote.</summary>
internal static class RecoveryCli
{
    /// <summary>Parses and invokes the command line, capturing the exit code and both output streams.</summary>
    public static async Task<CommandRun> Run(string[] arguments, CancellationToken cancellationToken)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var parsed = RecoveryCommand.Create().Parse(arguments);
        var exit = await parsed.InvokeAsync(new InvocationConfiguration { Output = output, Error = error }, cancellationToken);
        return new CommandRun(exit, output.ToString(), error.ToString());
    }
}
