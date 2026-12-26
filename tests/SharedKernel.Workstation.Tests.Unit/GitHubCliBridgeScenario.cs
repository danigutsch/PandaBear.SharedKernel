namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>An account with two installations of the GitHub CLI below its home directory.</summary>
internal sealed class GitHubCliBridgeScenario : IDisposable
{
    /// <summary>The token that the keyring holds.</summary>
    public const string Token = "example-token";

    private readonly TemporaryDirectory _home = new();

    /// <summary>Creates an account whose keyring has a login.</summary>
    public GitHubCliBridgeScenario()
    {
        Runner = ScriptedProcessRunner.Answering(Answer);
        File.WriteAllText(CredentialCli, string.Empty);
        File.WriteAllText(Cli, string.Empty);
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(RuntimeDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Gets the runner of the account.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets the path of the installation that holds the login.</summary>
    public string CredentialCli => Path.Join(_home.Path, "credential-gh");

    /// <summary>Gets the path of the installation that runs the commands.</summary>
    public string Cli => Path.Join(_home.Path, "gh");

    /// <summary>Gets the private runtime directory.</summary>
    public string RuntimeDirectory => Path.Join(_home.Path, "runtime");

    /// <summary>Gets or sets the answer to the query for the token.</summary>
    public ProcessOutput Status { get; set; } = new(0, Token + "\n");

    /// <summary>Gets or sets which calls of <c>/usr/bin/test</c> succeed.</summary>
    public Func<IReadOnlyList<string>, bool> Test { get; set; } = static arguments => arguments[0] is "-x" or "-O";

    /// <summary>Prepares a launch for a host.</summary>
    public async Task<GitHubCliLaunch> Prepare(string host, params string[] arguments)
    {
        GitHubCliBridgeDeclaration declaration = new(host, "~/credential-gh", "~/gh", "~/bin/gh");
        return await new GitHubCliBridge(declaration, Runner, _home.Path, RuntimeDirectory).Prepare(arguments, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _home.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run) =>
        run.FileName == "/usr/bin/test" ? new ProcessOutput(Test(run.Arguments) ? 0 : 1, string.Empty)
        : run.FileName == CredentialCli ? Status
        : throw new InvalidOperationException($"The account got {run.FileName}.");
}
