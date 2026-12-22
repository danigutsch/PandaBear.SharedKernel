namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// A repository with a built <c>Core.Tests</c> and a change to <c>src/Core</c>, whose Git and dotnet commands
/// <see cref="Script"/> answers. A test changes <see cref="Script"/> or <see cref="Repository"/> where its case differs.
/// </summary>
internal sealed class LocalCheckScenario : IDisposable
{
    private LocalCheckScenario()
    {
        Script = new LocalCheckScript(Repository);
        Processes = new ProcessLog(Script.Respond);
    }

    /// <summary>Gets the temporary repository.</summary>
    public RepositoryTestScope Repository { get; } = new();

    /// <summary>Gets the script that answers the commands.</summary>
    public LocalCheckScript Script { get; }

    /// <summary>Gets the log of the commands that the runs of this scenario started.</summary>
    public ProcessLog Processes { get; }

    /// <summary>Creates the starting state: every command succeeds and the change is in <c>src/Core</c>.</summary>
    public static LocalCheckScenario CoreChange() => new();

    /// <summary>Runs <c>local-check</c> against <c>origin/main</c> with <paramref name="extra"/> after it.</summary>
    public async Task<CommandRun> Check(params string[] extra) => await Invoke(LocalCheckReport.Check(extra));

    /// <summary>Invokes the tool with exactly <paramref name="args"/>.</summary>
    public async Task<CommandRun> Invoke(params string[] args) =>
        await RepositoryToolInvocation.Run(Repository.Root, args, Processes.Run, TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public void Dispose() => Repository.Dispose();
}
