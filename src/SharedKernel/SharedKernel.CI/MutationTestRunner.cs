namespace SharedKernel.CI;

/// <summary>
/// Runs each Stryker.NET config of <c>.config/sharedkernel-ci.json</c> in order, with the configured <c>dotnet-stryker</c>
/// installed on demand under the root, and stops at the first failure.
/// </summary>
public sealed class MutationTestRunner
{
    private readonly CiMachine _machine;

    /// <summary>Creates the runner from the machine that runs dotnet.</summary>
    /// <param name="machine">Runs the installation and Stryker.</param>
    /// <exception cref="ArgumentNullException"><paramref name="machine"/> is <see langword="null"/>.</exception>
    public MutationTestRunner(CiMachine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
    }

    /// <summary>Installs Stryker unless it is installed, then runs each config from its directory.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="output">Receives a line for each config and the output of each Stryker run.</param>
    /// <param name="ct">Cancels the running process.</param>
    /// <exception cref="InvalidOperationException">The configuration has no mutation runs, a config file is missing, or the installation or a run failed.</exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task Run(string root, TextWriter output, CancellationToken ct) => await Run(root, output, null, null, ct).ConfigureAwait(false);

    /// <summary>Installs Stryker unless it is installed, then runs one configured config, or each of them, from its directory.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="output">Receives a line for each config and the output of each Stryker run.</param>
    /// <param name="only">The repository-relative path of the one <c>mutation.configFiles</c> entry to run, or <see langword="null"/> to run every entry.</param>
    /// <param name="shard">The shard of <paramref name="only"/> to run, as <c>index/count</c> from <see cref="Plan"/>, or <see langword="null"/> for the whole config.</param>
    /// <param name="ct">Cancels the running process.</param>
    /// <exception cref="InvalidOperationException">The configuration has no mutation runs, <paramref name="only"/> is not configured, <paramref name="shard"/> is given without it or names no shard of it, a config file is missing, or the installation or a run failed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    public async Task Run(string root, TextWriter output, string? only, string? shard, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(output);
        var configuration = await CiConfigurationFile.Read(root, ct).ConfigureAwait(false);
        var mutation = configuration.Mutation ?? throw CiConfigurationFile.Invalid("$.mutation is required by run-mutation-tests.");
        // WHY: A run takes hours and a job can end it, so each line is written as Stryker prints it and not when it exits.
        await MutationTestRun.Run(
            root,
            mutation,
            only,
            shard,
            async (fileName, arguments, directory, token) => await _machine.RunStreaming(fileName, arguments, directory, output, token).ConfigureAwait(false),
            output,
            ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the jobs of a mutation run as a JSON array: one object for each config file, or for each shard of a config
    /// whose project has more source lines than <c>mutation.shardSourceLines</c>, with <c>config</c>, <c>shard</c>,
    /// <c>name</c> and <c>directory</c>.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="output">Receives the array on one line.</param>
    /// <param name="only">The one <c>mutation.configFiles</c> entry to plan, or <see langword="null"/> for every entry.</param>
    /// <param name="ct">Cancels the read of the configuration.</param>
    /// <exception cref="InvalidOperationException">The configuration has no mutation runs, <paramref name="only"/> is not configured, or a split config names no project.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    public static async Task Plan(string root, TextWriter output, string? only, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(output);
        var configuration = await CiConfigurationFile.Read(root, ct).ConfigureAwait(false);
        var mutation = configuration.Mutation ?? throw CiConfigurationFile.Invalid("$.mutation is required by plan-mutation-tests.");
        await output.WriteLineAsync(MutationPlan.Write(root, mutation, only).AsMemory(), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes a Markdown table with the mutation score of each config from the Stryker reports under
    /// <paramref name="reports"/>, and fails when a config has no report, the reports of a split config leave mutants out, a
    /// score is below its <c>mutation.minimumScores</c> entry, or an entry of the <c>mutation.exemptions</c> file matches no
    /// surviving mutant. Static mutants and exempt mutants do not count towards the score.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="reports">The directory that holds the <c>mutation-report.json</c> files, in any depth.</param>
    /// <param name="output">Receives the table and a line for each problem.</param>
    /// <param name="only">The one <c>mutation.configFiles</c> entry to check, or <see langword="null"/> for every entry.</param>
    /// <param name="ct">Cancels the read of the configuration.</param>
    /// <exception cref="InvalidOperationException">The configuration has no mutation runs, <paramref name="only"/> is not configured, the exemption file is invalid, or the check found a problem.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="root"/>, <paramref name="reports"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    public static async Task VerifyScore(string root, string reports, TextWriter output, string? only, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(output);
        var configuration = await CiConfigurationFile.Read(root, ct).ConfigureAwait(false);
        var mutation = configuration.Mutation ?? throw CiConfigurationFile.Invalid("$.mutation is required by verify-mutation-score.");
        if (!await MutationScore.Verify(root, mutation, reports, only, output).ConfigureAwait(false))
        {
            throw new InvalidOperationException("The mutation scores do not meet the configuration.");
        }
    }
}
