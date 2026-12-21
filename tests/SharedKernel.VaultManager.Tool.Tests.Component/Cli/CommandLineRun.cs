using System.CommandLine;
using System.CommandLine.Help;
using SharedKernel.Testing;
using SharedKernel.VaultManager.Tool.Tests.Component.Pipeline;

namespace SharedKernel.VaultManager.Tool.Tests.Component.Cli;

/// <summary>Invokes the <c>vault</c> command line and records the outcome.</summary>
internal static class CommandLineRun
{
    /// <summary>Runs <paramref name="args"/> on the real command tree with prompts that answer the new export password <see cref="TestPrompts.ExportPassword"/>.</summary>
    public static async Task<CommandRun> Run(params string[] args) =>
        await Run(new TestPrompts(TestPrompts.ExportPassword).Environment(), args);

    /// <summary>Runs <paramref name="args"/> on the real command tree in <paramref name="environment"/>.</summary>
    public static async Task<CommandRun> Run(VaultCommandEnvironment environment, params string[] args) =>
        await Invoke(environment, args, TestContext.Current.CancellationToken);

    /// <summary>Parses and invokes a command line on the real <c>vault</c> command tree with every output captured.</summary>
    public static async Task<CommandRun> Invoke(VaultCommandEnvironment environment, IReadOnlyList<string> args, CancellationToken ct) =>
        await Invoke(VaultCommandLine.Create(environment), args, ct);

    /// <summary>Parses and invokes a command line on a command tree with every output captured.</summary>
    public static async Task<CommandRun> Invoke(RootCommand command, IReadOnlyList<string> args, CancellationToken ct)
    {
        // WHY: help wraps at the width of the terminal running the tests; unwrapped help keeps assertions independent of it.
        var help = (HelpAction)command.Options.OfType<HelpOption>().First().Action!;
        help.MaxWidth = int.MaxValue;

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // WHY: signal handlers are process-wide, so test invocations leave Ctrl+C and SIGTERM to the test host.
        var configuration = new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null };
        int exitCode = await VaultCommandLine.Invoke(command, args, configuration, ct);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
