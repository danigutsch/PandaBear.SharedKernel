namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A working directory that runs the repo config command line with exactly the arguments a test passes.
/// </summary>
/// <remarks>
/// Use it when the test is about the command line itself, such as help, parse errors or the <c>--root</c> option, or
/// when another helper owns the repository. Unlike <see cref="RepoConfigScenario"/> it never adds <c>--root</c>. It
/// never asserts.
/// </remarks>
internal sealed class CommandLineScenario : IDisposable
{
    private readonly TemporaryRepoConfigWorkspace? _ownedWorkspace;

    private CommandLineScenario(string workingDirectory, TemporaryRepoConfigWorkspace? ownedWorkspace)
    {
        WorkingDirectory = workingDirectory;
        _ownedWorkspace = ownedWorkspace;
    }

    /// <summary>Gets the directory the command line runs in.</summary>
    public string WorkingDirectory { get; }

    /// <summary>Creates a scenario that runs in the system temporary directory, for commands that need no repository.</summary>
    public static CommandLineScenario OutsideRepository() => new(Path.GetTempPath(), ownedWorkspace: null);

    /// <summary>Creates a scenario that runs in a new empty directory, which disposal deletes.</summary>
    public static CommandLineScenario InEmptyDirectory()
    {
        var workspace = new TemporaryRepoConfigWorkspace();
        return new CommandLineScenario(workspace.RootPath, workspace);
    }

    /// <summary>Creates a scenario that runs in a directory that the caller owns.</summary>
    /// <param name="workingDirectory">The working directory, which disposal leaves in place.</param>
    public static CommandLineScenario In(string workingDirectory) => new(workingDirectory, ownedWorkspace: null);

    /// <summary>Returns whether a file exists at the path relative to the working directory.</summary>
    /// <param name="relativePath">The relative path of the file.</param>
    public bool FileExists(string relativePath) => File.Exists(Path.Combine(WorkingDirectory, relativePath));

    /// <summary>Runs the command line with the arguments as given and returns what it wrote.</summary>
    /// <param name="args">The command-line arguments.</param>
    public async Task<CommandRun> Run(params string[] args) =>
        await RepoConfigToolRunner.Capture(args, WorkingDirectory, httpClient: null, TestContext.Current.CancellationToken);

    /// <summary>Deletes the directory when the scenario created it.</summary>
    public void Dispose() => _ownedWorkspace?.Dispose();
}
