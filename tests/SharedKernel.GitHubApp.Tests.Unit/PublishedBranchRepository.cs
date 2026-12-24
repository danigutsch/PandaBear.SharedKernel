using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>
/// A maintainer's repository whose remote <c>origin</c> is a local bare repository with the published branch
/// <c>feature/a</c>. The checkout is on another branch, where the tests make the commits to add.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class PublishedBranchRepository : IDisposable
{
    /// <summary>The published branch.</summary>
    public const string Branch = "feature/a";

    private const string Workflow = ".github/workflows/ci.yml";
    private const string Shared = ".github/shared.yml";
    private const string BranchHooks = "branch-hooks";
    private const string BranchProgram = "tools/run";
    private static readonly string[] Hooks =
    [
        "commit-msg", "post-checkout", "post-commit", "post-index-change", "pre-commit", "pre-push", "prepare-commit-msg", "reference-transaction",
    ];

    private readonly TemporaryDirectory _remote = new();
    private readonly TemporaryGitRepository _repository = new();

    private PublishedBranchRepository()
    {
    }

    /// <summary>Gets the root directory of the maintainer's repository.</summary>
    public string RootPath => _repository.RootPath;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string BranchLog => Path.Combine(_remote.Path, "branch.log");

    private string MaintainerHooks => Path.Combine(_remote.Path, "maintainer-hooks");

    private string MaintainerHookLog => Path.Combine(_remote.Path, "maintainer-hook.log");

    /// <summary>Creates the remote and the repository, with one commit on the published branch that the checkout does not have.</summary>
    public static async Task<PublishedBranchRepository> Create()
    {
        var scenario = new PublishedBranchRepository();
        await scenario._repository.Initialize(Ct);
        await scenario.Git("init", "--quiet", "--bare", scenario._remote.Path);
        await scenario.Git("remote", "add", "origin", scenario._remote.Path);
        await scenario.Git("config", "core.hooksPath", scenario.MaintainerHooks);
        scenario._repository.WriteText(Shared, "a\nb\nc\nd\ne\n");
        scenario._repository.WriteText(".gitattributes", "# none\n");
        await scenario.Git("add", Shared, ".gitattributes");
        await scenario._repository.Commit(Workflow, "on: push\n", "ci: base", Ct);
        await scenario.Git("checkout", "--quiet", "-b", "published");
        await scenario._repository.Commit("feature.txt", "feature\n", "feat: published", Ct);
        await scenario.Git("push", "--quiet", "origin", "published:refs/heads/" + Branch);
        await scenario.Git("checkout", "--quiet", "-b", "local", "HEAD~1");
        await scenario.Git("branch", "--quiet", "-D", "published");
        await scenario.Git("update-ref", "refs/remotes/origin/" + Branch, "HEAD");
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

    /// <summary>Commits a rename of a file without a change of its content to the checkout and returns the commit id.</summary>
    public async Task<string> CommitRename(string newPath)
    {
        await Git("mv", Shared, newPath);
        await Git("commit", "--quiet", "-m", "ci: rename " + Shared);
        return await Git("rev-parse", "HEAD");
    }

    /// <summary>Commits a change of the last line of a file whose first line <see cref="PublishProgramOnTheBranch"/> changes, and returns the commit id.</summary>
    public async Task<string> CommitSharedFile() => await Commit(Shared, "a\nb\nc\nd\nE\n");

    /// <summary>Commits as another author with a message that <c>git commit</c> would clean up, configures another commit encoding, and returns the commit id.</summary>
    public async Task<string> CommitAsAnotherAuthor()
    {
        _repository.WriteText(Workflow, "on: pull_request\n");
        await Git("add", Workflow);
        await Git("commit", "--quiet", "--cleanup=verbatim", "--author=Zoë Ångström <zoe@example.invalid>", "--date=2020-02-03T04:05:06+0130", "--message", "ci: ünïcode\n\n# kept\n\n\nBody  \n\nRefs: x\n\n");
        await Git("config", "i18n.commitEncoding", "ISO-8859-1");
        return await Git("rev-parse", "HEAD");
    }

    /// <summary>Publishes another change of the workflow file on the remote branch, which conflicts with <see cref="CommitWorkflow"/>.</summary>
    public async Task PublishConflictingWorkflow() => await PublishOnTheBranch(async () => await Commit(Workflow, "on: schedule\n"));

    /// <summary>Publishes the changes of a local commit on the remote branch, in a commit of its own.</summary>
    public async Task PublishTheChangesOf(string commit) => await PublishOnTheBranch(async () => await Git("cherry-pick", commit));

    /// <summary>Makes another writer add a commit to the remote branch after the tool fetched it.</summary>
    public async Task MoveTheBranchAfterTheFetch()
    {
        var tip = await RemoteTip();
        await PublishConflictingWorkflow();
        var other = await RemoteTip();
        await RemoteGit("update-ref", "refs/heads/" + Branch, tip);
        await RunAfterTheFetch($"git --git-dir='{_remote.Path}' update-ref refs/heads/{Branch} {other}");
    }

    /// <summary>Makes another writer remove the last commit of the remote branch after the tool fetched it.</summary>
    public async Task RewindTheBranchAfterTheFetch() => await RunAfterTheFetch($"git --git-dir='{_remote.Path}' update-ref refs/heads/{Branch} refs/heads/{Branch}~1");

    /// <summary>Makes another writer delete the remote branch after the tool fetched it.</summary>
    public async Task DeleteTheBranchAfterTheFetch() => await RunAfterTheFetch($"git --git-dir='{_remote.Path}' update-ref -d refs/heads/{Branch}");

    /// <summary>
    /// Publishes hooks on the remote branch and makes the repository look for its hooks in a directory relative to a
    /// working tree, so that a working tree of the published branch finds the published hooks.
    /// </summary>
    public async Task PublishHooksOnTheBranch()
    {
        await PublishOnTheBranch(async () =>
        {
            WriteHooks(Path.Combine(_repository.RootPath, BranchHooks), BranchLog);
            await Git("add", BranchHooks);
            await Git("commit", "--quiet", "-m", "chore: hooks");
        });
        await Git("config", "core.hooksPath", BranchHooks);
    }

    /// <summary>
    /// Publishes the program <c>tools/run</c> and a <c>.gitattributes</c> file that selects <paramref name="attribute"/> on the
    /// remote branch, and sets <paramref name="key"/> of the maintainer's repository to <paramref name="command"/>. The repository also renormalizes merges, which makes <c>git</c> read the attributes of the merged files.
    /// </summary>
    public async Task PublishProgramOnTheBranch(string attribute, string key, string command)
    {
        await PublishOnTheBranch(async () =>
        {
            _repository.WriteText(BranchProgram, string.Empty);
            WriteScript(Path.Combine(_repository.RootPath, BranchProgram), $"echo \"ran $*\" >> '{BranchLog}'\n[ $# -gt 0 ] || cat");
            _repository.WriteText(".gitattributes", $"*.yml {attribute}\n");
            _repository.WriteText(Shared, "A\nb\nc\nd\ne\n");
            await Git("add", BranchProgram, ".gitattributes", Shared);
            await Git("commit", "--quiet", "-m", "chore: program");
        });
        await Git("config", "merge.renormalize", "true");
        await Git("config", key, command);
    }

    /// <summary>Gets whether a hook or a program that the remote branch published ran.</summary>
    public bool BranchProgramRan => File.Exists(BranchLog);

    /// <summary>Installs hooks in the maintainer's own hooks directory, which record that they ran.</summary>
    public void InstallMaintainerHooks() => WriteHooks(MaintainerHooks, MaintainerHookLog);

    /// <summary>Returns the names of the maintainer's hooks that ran.</summary>
    public string[] MaintainerHooksThatRan() => [.. File.ReadAllLines(MaintainerHookLog).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>Configures commit signing with a program that signs and that reports <paramref name="status"/> for each signature.</summary>
    public async Task SignCommits(string status) => await Sign(":", $"printf '[GNUPG:] {status}\\n'");

    /// <summary>Configures commit signing with a program that signs, and that stops the <c>git</c> process that asks it to verify.</summary>
    public async Task SignCommitsThatCannotBeRead() => await Sign(":", "kill -9 $PPID");

    /// <summary>Configures commit signing with a program that fails to sign.</summary>
    public async Task FailToSignCommits() => await Sign("exit 1", ":");

    /// <summary>Makes <c>git push</c> push submodules instead of the branch, and <c>git fetch</c> fetch a submodule whose remote is gone.</summary>
    public async Task ConfigureSubmoduleRecursion()
    {
        var submodule = Directory.CreateDirectory(Path.Combine(_repository.RootPath, "sub")).FullName;
        await Git("init", "--quiet", submodule);
        await Git("-C", submodule, "-c", "user.name=Test Author", "-c", "user.email=test@example.invalid", "commit", "--quiet", "--allow-empty", "-m", "chore: submodule");
        var url = "file://" + Path.Combine(_remote.Path, "missing");
        await Git("-C", submodule, "remote", "add", "origin", url);
        _repository.WriteText(".gitmodules", $"[submodule \"sub\"]\n\tpath = sub\n\turl = {url}\n");
        await Git("add", ".gitmodules", "sub");
        await Git("commit", "--quiet", "-m", "chore: add a submodule");
        await Git("config", "submodule.sub.url", url);
        await Git("config", "fetch.recurseSubmodules", "true");
        await Git("config", "push.recurseSubmodules", "only");
    }

    /// <summary>Installs a <c>git</c> whose <c>merge-tree</c> refuses its options, as an old version does, and returns the environment of a process that finds it.</summary>
    public IReadOnlyDictionary<string, string?> InstallOldGit()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_remote.Path, "old-git")).FullName;
        var git = PathExecutableResolver.Default.Find("git").ShouldNotBeNull();
        WriteScript(Path.Combine(directory, "git"), $"[ \"$1\" = merge-tree ] && {{ echo 'usage: git merge-tree' >&2; exit 129; }}\nexec '{git}' \"$@\"");
        return new Dictionary<string, string?>(_repository.GitEnvironment, StringComparer.Ordinal)
        {
            ["PATH"] = directory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
        };
    }

    /// <summary>Adds local commits to the published branch with <see cref="BranchCommitAdder.Add"/> and returns their ids on it.</summary>
    public async Task<IReadOnlyList<string>> Add(params string[] commits) =>
        await new BranchCommitAdder(RootPath).Add("origin", Branch, [.. commits.Select(static commit => new LocalCommit(commit, "x", ["x"]))], Ct);

    /// <summary>Returns the id of the published branch's tip on the remote.</summary>
    public async Task<string> RemoteTip() => await RemoteGit("rev-parse", "refs/heads/" + Branch);

    /// <summary>Returns whether the published branch is on the remote.</summary>
    public async Task<bool> RemoteHasTheBranch()
    {
        var refs = await RemoteGit("for-each-ref", "refs/heads/" + Branch);
        return refs.Length > 0;
    }

    /// <summary>Returns whether the tool fetched the published branch.</summary>
    public async Task<bool> HasFetched()
    {
        var tracked = await Git("rev-parse", "refs/remotes/origin/" + Branch);
        var published = await RemoteTip();
        return tracked == published;
    }

    /// <summary>Returns a commit object from its author line on, without its committer line: the author, other headers and the message.</summary>
    public async Task<string> Authorship(string commit)
    {
        var text = await _repository.RunGit(["cat-file", "commit", commit], Ct);
        return string.Join('\n', text.Split('\n').SkipWhile(static line => !line.StartsWith("author ", StringComparison.Ordinal)).Where(static line => !line.StartsWith("committer ", StringComparison.Ordinal)));
    }

    /// <summary>Returns the committer of a commit.</summary>
    public async Task<string> Committer(string commit) => await Git("show", "--no-patch", "--format=%cn <%ce>", commit);

    /// <summary>Returns the ids of the commits on the published branch, newest first.</summary>
    public async Task<string[]> RemoteHistory()
    {
        var history = await RemoteGit("rev-list", "refs/heads/" + Branch);
        return history.Split('\n');
    }

    /// <summary>Returns the content of a file on the published branch.</summary>
    public async Task<string> RemoteFile(string path) => await RemoteGit("show", $"refs/heads/{Branch}:{path}");

    /// <summary>Describes what the tool must not change in the repository: worktrees, branches and the checkout.</summary>
    public async Task<string> LocalState() => string.Join(
        '\n',
        await Git("worktree", "list", "--porcelain"),
        await Git("for-each-ref", "refs/heads"),
        await Git("status", "--branch", "--porcelain"));

    /// <inheritdoc />
    public void Dispose()
    {
        _repository.Dispose();
        _remote.Dispose();
    }

    private async Task PublishOnTheBranch(Func<Task> commit)
    {
        await Git("checkout", "--quiet", "--detach");
        await Git("fetch", "--quiet", _remote.Path, "refs/heads/" + Branch);
        await Git("checkout", "--quiet", "FETCH_HEAD");
        await commit();
        await Git("push", "--quiet", _remote.Path, "HEAD:refs/heads/" + Branch);
        await Git("checkout", "--quiet", "local");
    }

    /// <summary>Runs <paramref name="command"/> from the maintainer's signing program, which <c>git</c> starts after the fetch and before the push.</summary>
    private async Task RunAfterTheFetch(string command) => await Sign(command, ":");

    private async Task Sign(string beforeSigning, string verify)
    {
        var program = Path.Combine(_remote.Path, "signer");
        WriteScript(program, $"""
            case " $* " in
              *" --verify "*) {verify} ;;
              *) {beforeSigning}; cat > /dev/null; printf '[GNUPG:] SIG_CREATED \n' >&2; printf -- '-----BEGIN PGP SIGNATURE-----\n\nfake\n-----END PGP SIGNATURE-----\n' ;;
            esac
            """);
        await Git("config", "gpg.format", "openpgp");
        await Git("config", "gpg.program", program);
        await Git("config", "user.signingKey", "test");
        await Git("config", "commit.gpgSign", "true");
    }

    private static void WriteHooks(string directory, string log)
    {
        Directory.CreateDirectory(directory);
        foreach (var hook in Hooks)
        {
            WriteScript(Path.Combine(directory, hook), $"echo {hook} >> '{log}'");
        }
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
