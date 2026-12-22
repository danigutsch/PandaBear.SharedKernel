using System.CommandLine;
using System.CommandLine.Help;
using SharedKernel.Testing;

namespace SharedKernel.VaultManager.Tool.Tests.Component.Cli;

/// <summary>Exit code and captured output of one command-line invocation.</summary>
/// <param name="ExitCode">Exit code.</param>
/// <param name="Output">Standard output.</param>
/// <param name="Error">Standard error.</param>
internal sealed record CommandLineRun(int ExitCode, string Output, string Error)
{
    /// <summary>Parses and invokes a command line on the real <c>vault</c> command tree with every output captured.</summary>
    public static async Task<CommandLineRun> Invoke(VaultCommandEnvironment environment, IReadOnlyList<string> args, CancellationToken ct) =>
        await Invoke(VaultCommandLine.Create(environment), args, ct);

    /// <summary>Parses and invokes a command line on a command tree with every output captured.</summary>
    public static async Task<CommandLineRun> Invoke(RootCommand command, IReadOnlyList<string> args, CancellationToken ct)
    {
        // WHY: help wraps at the width of the terminal running the tests; unwrapped help keeps assertions independent of it.
        var help = (HelpAction)command.Options.OfType<HelpOption>().First().Action!;
        help.MaxWidth = int.MaxValue;

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // WHY: signal handlers are process-wide, so test invocations leave Ctrl+C and SIGTERM to the test host.
        var configuration = new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null };
        int exitCode = await VaultCommandLine.Invoke(command, args, configuration, ct);
        return new CommandLineRun(exitCode, output.ToString(), error.ToString());
    }
}
