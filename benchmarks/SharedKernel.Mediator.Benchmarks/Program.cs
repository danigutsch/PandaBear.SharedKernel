using BenchmarkDotNet.Running;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>
/// Runs the SharedKernel.Mediator benchmark suite.
/// </summary>
internal static class Program
{
    /// <summary>
    /// Starts the benchmark host.
    /// </summary>
    /// <param name="args">Command-line arguments forwarded to BenchmarkDotNet.</param>
    public static async Task<int> Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--analyzer-regression")
        {
            return await AnalyzerRegressionCommand.Run(args[1..]).ConfigureAwait(false);
        }

        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
        return 0;
    }
}
