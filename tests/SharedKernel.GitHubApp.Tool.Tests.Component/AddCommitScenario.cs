using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>
/// A maintainer's repository whose remote <c>origin</c> is a local bare repository with the published branch
/// <c>feature/a</c>. The checkout is on another branch, where the tests make the commits to add.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class AddCommitScenario : IDisposable
{
    /// <summary>The published branch.</summary>
    public const string Branch = "feature/a";

    private const string Workflow = ".github/workflows/ci.yml";
    private const string BranchHooks = "branch-hooks";
    private readonly TemporaryDirectory _remote = new();
    private readonly TemporaryGitRepository _repository = new();

    private AddCommitScenario() => Tool = new ToolHarness { WorkingDirectory = _repository.RootPath };

    /// <summary>Gets the tool, whose working directory is the maintainer's repository.</summary>
    public ToolHarness Tool { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string BranchHookLog => Path.Combine(_remote.Path, "branch-hook.log");

    private string WorktreeLog => Path.Combine(_remote.Path, "worktree.log");

    /// <summary>Creates the remote and the repository, with one commit on the published branch that the checkout does not have.</summary>
    public static async Task<AddCommitScenario> Create()
    {
        var scenario = new AddCommitScenario();
        await scenario._repository.Initialize(Ct);
        await scenario.Git("init", "--quiet", "--bare", scenario._remote.Path);
        await scenario.Git("remote", "add", "origin", scenario._remote.Path);
        await scenario.Git("config", "core.hooksPath", Path.Combine(scenario._remote.Path, "maintainer-hooks"));
        await scenario._repository.Commit(Workflow, "on: push\n", "ci: base", Ct);
        await scenario.Git("checkout", "--quiet", "-b", "published");
        await scenario._repository.Commit("feature.txt", "feature\n", "feat: published", Ct);
        await scenario.Git("push", "--quiet", "origin", "published:refs/heads/" + Branch);
        await scenario.Git("checkout", "--quiet", "-b", "local", "HEAD~1");
        await scenario.Git("branch", "--quiet", "-D", "published");
        await scenario.Git("update-ref", "refs/remotes/origin/" + Branch, "HEAD");
        scenario.WriteWorktreeHook(string.Empty);
        return scenario;
    }

    /// <summary>Commits a change of the workflow file to the checkout and returns the commit id.</summary>
    public async Task<string> CommitWorkflow(string content = "on: pull_request\n") => await Commit(Workflow, content);

    /// <summary>Commits <paramref name="content"/> to <paramref name="path"/> in the checkout and returns the commit id.</summary>
    public async Task<string> Commit(string path, string content)
    {
        await _repository.Commit(path, content, "ci: change " + path, Ct);
        return await Git("rev-parse", "HEAD");
    }

    /// <summary>Publishes another change of the workflow file on the remote branch, which conflicts with <see cref="CommitWorkflow"/>.</summary>
    public async Task PublishConflictingWorkflow()
    {
        var id = await OtherWriterCommit();
        await RemoteGit("update-ref", "refs/heads/" + Branch, id);
    }

    /// <summary>Makes another writer move the remote branch right after the tool fetched it.</summary>
    public async Task MoveTheBranchAfterTheFetch()
    {
        var id = await OtherWriterCommit();
        WriteWorktreeHook($"git --git-dir='{_remote.Path}' update-ref refs/heads/{Branch} {id}\n");
    }

    /// <summary>
    /// Publishes hooks on the remote branch and makes the repository look for its hooks in a directory relative to a
    /// working tree, so that a working tree of the published branch finds the published hooks.
    /// </summary>
    public async Task PublishHooksOnTheBranch()
    {
        await Git("checkout", "--quiet", "--detach");
        await Git("fetch", "--quiet", "origin", "refs/heads/" + Branch);
        await Git("checkout", "--quiet", "FETCH_HEAD");
        var hooks = Directory.CreateDirectory(Path.Combine(_repository.RootPath, BranchHooks));
        foreach (var hook in new[] { "post-checkout", "post-commit", "prepare-commit-msg", "commit-msg" })
        {
            WriteScript(Path.Combine(hooks.FullName, hook), $"echo {hook} >> '{BranchHookLog}'");
        }

        await Git("add", BranchHooks);
        await Git("commit", "--quiet", "--no-verify", "-m", "chore: hooks");
        await Git("push", "--quiet", "origin", "HEAD:refs/heads/" + Branch);
        await Git("checkout", "--quiet", "local");
        await Git("config", "core.hooksPath", BranchHooks);
    }

    /// <summary>Gets whether a hook that the remote branch published ran.</summary>
    public bool BranchHookRan => File.Exists(BranchHookLog);

    /// <summary>Makes the creation of the worktree fail after <c>git</c> registered it.</summary>
    public void FailTheWorktreeCreation() => WriteWorktreeHook("exit 1\n");

    /// <summary>Configures commit signing with a program that signs and that reports <paramref name="status"/> for each signature.</summary>
    public async Task SignCommits(string status)
    {
        var program = Path.Combine(_remote.Path, "signer");
        WriteScript(program, $"""
            case " $* " in
              *" --verify "*) printf '[GNUPG:] {status}\n' ;;
              *) cat > /dev/null; printf '[GNUPG:] SIG_CREATED \n' >&2; printf -- '-----BEGIN PGP SIGNATURE-----\n\nfake\n-----END PGP SIGNATURE-----\n' ;;
            esac
            """);
        await Git("config", "gpg.format", "openpgp");
        await Git("config", "gpg.program", program);
        await Git("config", "user.signingKey", "test");
        await Git("config", "commit.gpgSign", "true");
    }

    /// <summary>Returns the id of the published branch's tip on the remote.</summary>
    public async Task<string> RemoteTip() => await RemoteGit("rev-parse", "refs/heads/" + Branch);

    /// <summary>Returns the ids of the commits on the published branch, newest first.</summary>
    public async Task<string[]> RemoteHistory()
    {
        var history = await RemoteGit("rev-list", "refs/heads/" + Branch);
        return history.Split('\n');
    }

    /// <summary>Returns the content of a file on the published branch.</summary>
    public async Task<string> RemoteFile(string path) => await RemoteGit("show", $"refs/heads/{Branch}:{path}");

    /// <summary>Describes what the tool must not change in the repository: worktrees, branches, the checkout and its state.</summary>
    public async Task<string> LocalState() => string.Join(
        '\n',
        await Git("worktree", "list", "--porcelain"),
        await Git("for-each-ref", "refs/heads"),
        await Git("status", "--branch", "--porcelain"),
        File.Exists(Path.Combine(_repository.RootPath, ".git", "CHERRY_PICK_HEAD")) ? "cherry-pick in progress" : "no cherry-pick");

    /// <summary>Returns the directory of the worktree that the tool created.</summary>
    public string CreatedWorktree() => File.ReadAllLines(WorktreeLog).ShouldHaveSingleItem();

    /// <summary>Gets whether the tool created a worktree.</summary>
    public bool HasCreatedWorktree => File.Exists(WorktreeLog);

    /// <summary>Runs <c>add-commit</c> for the published branch.</summary>
    public async Task<ToolResult> AddCommit(params string[] more) => await Tool.Run(["add-commit", "--branch", Branch, .. more]);

    /// <inheritdoc />
    public void Dispose()
    {
        Tool.Dispose();
        _repository.Dispose();
        _remote.Dispose();
    }

    private async Task<string> OtherWriterCommit()
    {
        await Git("checkout", "--quiet", "--detach");
        await Git("fetch", "--quiet", "origin", "refs/heads/" + Branch);
        await Git("checkout", "--quiet", "FETCH_HEAD");
        var id = await Commit(Workflow, "on: schedule\n");
        await Git("push", "--quiet", "origin", "HEAD:refs/heads/other");
        await Git("checkout", "--quiet", "local");
        return id;
    }

    private void WriteWorktreeHook(string command)
    {
        var hooks = Directory.CreateDirectory(Path.Combine(_remote.Path, "maintainer-hooks"));
        WriteScript(Path.Combine(hooks.FullName, "post-checkout"), $"""
            case "$(git rev-parse --git-dir)" in
              */worktrees/*) pwd >> '{WorktreeLog}'
              {command};;
            esac
            """);
    }

    private static void WriteScript(string path, string body)
    {
        File.WriteAllText(path, "#!/bin/sh\n" + body + "\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private async Task<string> RemoteGit(params string[] arguments) => await Git(["--git-dir=" + _remote.Path, .. arguments]);

    private async Task<string> Git(params string[] arguments)
    {
        var output = await _repository.RunGit(arguments, Ct);
        return output.TrimEnd();
    }
}
