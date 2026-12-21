using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Invokes commands and records their exit code, standard output and standard error.</summary>
/// <remarks>The harness never asserts; the caller asserts on the returned <see cref="CommandRun"/>.</remarks>
internal static class InventoryCommandHarness
{
    /// <summary>Runs the operator command line with the specified arguments.</summary>
    /// <param name="args">The command-line arguments.</param>
    public static async Task<CommandRun> Invoke(params string[] args) => await Capture(InventoryCommandLine.Create().Parse(args));

    /// <summary>Invokes a parsed command line and records what it wrote.</summary>
    /// <param name="parsed">The parsed command line.</param>
    /// <param name="cancellationToken">The token that cancels the command, or <see langword="null"/> for the token of the running test.</param>
    public static async Task<CommandRun> Capture(ParseResult parsed, CancellationToken? cancellationToken = null) =>
        await Capture(async io => await parsed.InvokeAsync(io, cancellationToken ?? TestContext.Current.CancellationToken));

    /// <summary>Runs an operation that writes to a command configuration and records what it wrote.</summary>
    /// <param name="operation">The operation, which returns the exit code.</param>
    public static async Task<CommandRun> Capture(Func<InvocationConfiguration, Task<int>> operation)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await operation(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null });
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
