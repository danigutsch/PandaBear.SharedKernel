using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>
/// One local repository and two machines with stored credentials: <see cref="Clean"/> keeps them in an owner-only
/// directory that no link leads to, and a test changes the directory of <see cref="Tool"/>. The same command gives the
/// same standard output on both unless the change matters.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class CredentialDirectoryScenario : IDisposable
{
    private const UnixFileMode OwnerDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly MergeScenario _repository;

    private CredentialDirectoryScenario(MergeScenario repository)
    {
        _repository = repository;
        Clean = new ToolHarness { WorkingDirectory = repository.Tool.WorkingDirectory };
        Clean.Install();
        foreach (var (branch, tip) in Tool.GitHub.Heads)
        {
            Clean.GitHub.Heads[branch] = tip;
        }

        Clean.GitHub.MergeTree = Tool.GitHub.MergeTree;
    }

    /// <summary>Gets the machine whose credential directory a test changes.</summary>
    public ToolHarness Tool => _repository.Tool;

    /// <summary>Gets the machine whose credential directory keeps every rule.</summary>
    public ToolHarness Clean { get; }

    /// <summary>Gets a file that holds a token.</summary>
    public string TokenFile => _repository.TokenFile;

    /// <summary>Creates the repository and both machines.</summary>
    public static async Task<CredentialDirectoryScenario> Create()
    {
        var repository = await MergeScenario.Create().ConfigureAwait(false);
        await repository.AnswerTheLocalTree().ConfigureAwait(false);
        return new CredentialDirectoryScenario(repository);
    }

    /// <summary>Gets a command line of <paramref name="command"/> without the source of its credentials and without <c>--force</c>.</summary>
    public static string[] CommandLine(string command) => command switch
    {
        "token" => ["token", "--permissions", "contents=read", "--repository", "r"],
        "publish" => ["publish", "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD"],
        "merge" => ["merge", "--repo", "o/r", "--branch", "feature/upper", "--from", "feature/lower"],
        "verify-live" => ["verify-live", "--repo", "o/r"],
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "No such command."),
    };

    /// <summary>Runs <paramref name="command"/> on <paramref name="machine"/> so that it reads the credential directory.</summary>
    public static async Task<ToolResult> Run(ToolHarness machine, string command) =>
        await machine.Run([.. CommandLine(command), "--directory", machine.Credentials, .. command == "token" ? Array.Empty<string>() : ["--force"]]).ConfigureAwait(false);

    /// <summary>Lets the group of the credential directory of <see cref="Tool"/> list and enter it.</summary>
    public void LetTheGroupIn() => File.SetUnixFileMode(Tool.Credentials, OwnerDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);

    /// <summary>Moves the credential directory of <see cref="Tool"/> and leaves a symbolic link in its place.</summary>
    public void LinkTheDirectory() => MoveBehindLink(Tool.Credentials);

    /// <summary>Moves the parent of the credential directory of <see cref="Tool"/>, leaves a symbolic link in its place and returns the link.</summary>
    public string LinkTheParent() => MoveBehindLink(Path.GetDirectoryName(Tool.Credentials)!);

    /// <inheritdoc />
    public void Dispose()
    {
        Clean.Dispose();
        _repository.Dispose();
    }

    private string MoveBehindLink(string path)
    {
        var target = Path.Combine(Tool.Home, "moved");
        Directory.Move(path, target);
        Directory.CreateSymbolicLink(path, target);
        return path;
    }
}
