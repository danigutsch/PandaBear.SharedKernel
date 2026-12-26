using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>
/// A checkout, a bare remote behind an SSH address and throwaway SSH keys of an operator whose identity and signing key are only in a private
/// global Git configuration. The signer starts with the variables of a Git hook and with forge tokens, and never sees the
/// configuration, keys or agents of this machine.
/// </summary>
internal sealed class SigningRepository : IDisposable
{
    /// <summary>The references of signed commits that wait for their publication.</summary>
    public const string CandidateRefs = "refs/signing/branch/";

    /// <summary>Every reference that the signer keeps.</summary>
    public const string SigningRefs = "refs/signing/";

    /// <summary>The value of every forge token variable that the signer inherits.</summary>
    public const string TokenMarker = "credential-marker";

    /// <summary>Stands for the review value that a preview shows right before the signer starts.</summary>
    public const string CurrentReview = "current";

    private const string ReviewLabel = "review: ";
    private const string DenyNonFastForwards = "receive.denyNonFastForwards";

    private readonly TemporaryDirectory _root = new();
    private readonly Dictionary<string, string?> _environment;
    private readonly Dictionary<string, string?> _inherited = new(StringComparer.Ordinal);

    private SigningRepository()
    {
        var home = Directory.CreateDirectory(At("home")).FullName;
        _environment = new Dictionary<string, string?>(TestGit.Environment, StringComparer.Ordinal)
        {
            ["HOME"] = home,
            ["XDG_CONFIG_HOME"] = Path.Join(home, ".config"),
            ["GNUPGHOME"] = Path.Join(home, ".gnupg"),
            ["SSH_AUTH_SOCK"] = null,
            ["SSH_ASKPASS"] = null,
            ["GIT_ASKPASS"] = null,
            ["GIT_SSH"] = null,
            ["GIT_EDITOR"] = null,
            ["GIT_PROXY_COMMAND"] = null,
            ["GIT_CONFIG_PARAMETERS"] = null,
            ["GIT_CONFIG_GLOBAL"] = OperatorConfiguration,
            ["GIT_SSH_COMMAND"] = "sh " + FakeExecutable.Quote(At("ssh").Replace('\\', '/')),
            ["GIT_SSH_VARIANT"] = "ssh",
        };
        File.WriteAllText(At("ssh"), "for command; do :; done\nexec sh -c \"git ${command#git-}\"\n");
        Directory.CreateDirectory(Checkout);
    }

    /// <summary>Gets the programs that the signer finds: those of its <c>PATH</c>, unless a test sets another one.</summary>
    public ExecutableMap Executables { get; } = new();

    /// <summary>Gets the checkout, whose path has a space.</summary>
    public string Checkout => At("topic checkout");

    /// <summary>Gets the bare remote.</summary>
    public string Origin => At("synthetic.git");

    /// <summary>Gets the push address of the bare remote, whose host is a program that runs the command on this machine.</summary>
    public string Address => "ssh://git@example.invalid/" + Origin.Replace('\\', '/').TrimStart('/');

    /// <summary>Gets the global Git configuration of the operator.</summary>
    public string OperatorConfiguration => At("operator-configuration");

    /// <summary>Gets the private key of the operator.</summary>
    public string Key => At("synthetic-key");

    /// <summary>Gets the tracked file.</summary>
    public string TrackedFile => Path.Join(Checkout, "tracked");

    /// <summary>Gets or sets the time limit of each program.</summary>
    public TimeSpan Timeout { get; set; } = GitStartInfo.Timeout;

    private string AllowedSigners => At("allowed");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Creates a checkout on <c>main</c> with one unsigned commit and a trusted operator key.</summary>
    public static async Task<SigningRepository> WithUnsignedHead()
    {
        var repository = new SigningRepository();
        await repository.CreateKey(repository.Key);
        await repository.Trust(repository.Key);
        foreach (var (name, value) in ((string, string)[])[
            ("user.name", "Operator"), ("user.email", "operator@example.invalid"), ("gpg.format", "ssh"),
            ("user.signingkey", repository.Key), ("gpg.ssh.allowedSignersFile", repository.AllowedSigners)])
        {
            await repository.Git("config", "--global", name, value);
        }

        await repository.Git("init", "--quiet", "-b", "main");
        await repository.WriteTracked("committed");
        await repository.Git("add", "tracked");
        await repository.AddCommit("base");
        return repository;
    }

    /// <summary>Creates a published <c>main</c> and a published branch <c>topic</c> of two unsigned commits.</summary>
    public static async Task<SigningRepository> WithPublishedTopic()
    {
        var repository = await WithUnsignedHead();
        await TestGit.Run(repository._root.Path, ["init", "--quiet", "--bare", "-b", "main", repository.Origin], Cancellation);
        await repository.Git("remote", "add", "origin", repository.Address);
        await repository.Git("push", "--quiet", "-u", "origin", "main");
        await repository.Git("switch", "--quiet", "-c", "topic");
        await repository.WriteTracked("topic");
        await repository.Git("add", "tracked");
        await repository.AddCommit("feat: first topic change", "--author", "Original Author <original@example.invalid>");
        await repository.AddCommit("fix: second topic change", "-m", "preserve this body");
        await repository.Git("push", "--quiet", "-u", "origin", "topic");
        return repository;
    }

    /// <summary>Creates a branch <c>topic</c> of two unsigned commits whose upstream branch does not exist on the remote.</summary>
    public static async Task<SigningRepository> WithUnpublishedTopic()
    {
        var repository = await WithPublishedTopic();
        await repository.OriginGit("update-ref", "-d", "refs/heads/topic");
        await repository.Git("update-ref", "-d", "refs/remotes/origin/topic");
        return repository;
    }

    /// <summary>Creates a published topic whose signed candidate exists, although the remote refused to take it.</summary>
    public static async Task<(SigningRepository Repository, string Candidate)> WithRefusedPublication()
    {
        var repository = await WithPublishedTopic();
        await repository.RefuseRewrites();
        var refused = await repository.SignBranch(apply: true);
        refused.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        return (repository, await repository.Candidate());
    }

    /// <summary>Returns a path beside the checkout.</summary>
    public string At(string name) => Path.Join(_root.Path, name);

    /// <summary>Returns a path beside the checkout as a shell reads it on every platform, with escapes of the name kept.</summary>
    public string SlashAt(string name) => _root.Path.Replace('\\', '/') + "/" + name;

    /// <summary>Runs Git in the checkout and returns its output.</summary>
    public async Task<string> Git(params string[] arguments) => await Git(Checkout, arguments);

    /// <summary>Runs Git in the remote and returns its output.</summary>
    public async Task<string> OriginGit(params string[] arguments) => await Git(Origin, arguments);

    /// <summary>Returns the commit of a revision in the checkout.</summary>
    public async Task<string> Id(string revision) => await Git("rev-parse", revision);

    /// <summary>Returns the tip of a branch of the remote.</summary>
    public async Task<string> OriginTip(string branch = "topic") => await OriginGit("rev-parse", "refs/heads/" + branch);

    /// <summary>Returns the signed candidate that waits for its publication.</summary>
    public async Task<string> Candidate() => await Git("for-each-ref", "--format=%(objectname)", CandidateRefs);

    /// <summary>Adds an empty unsigned commit or, after <c>git add</c>, one with the staged changes.</summary>
    public async Task AddCommit(string message, params string[] options) =>
        await Git(["commit", "--quiet", "--allow-empty", "--no-gpg-sign", "-m", message, .. options]);

    /// <summary>Writes the tracked file.</summary>
    public async Task WriteTracked(string text) => await File.WriteAllTextAsync(TrackedFile, text, Cancellation);

    /// <summary>Creates a key without a passphrase.</summary>
    public async Task CreateKey(string path)
    {
        var keygen = PathExecutableResolver.Default.Resolve("ssh-keygen");
        var result = await TestProcess.Run(keygen, _root.Path, ["-q", "-t", "ed25519", "-N", "", "-C", "synthetic", "-f", path], Cancellation);
        result.ExitCode.ShouldBe(0, result.StandardError);
    }

    /// <summary>Returns the public half of a key.</summary>
    public static async Task<string> PublicKey(string path)
    {
        var text = await File.ReadAllTextAsync(path + ".pub", Cancellation);
        return text.Trim();
    }

    /// <summary>Adds a key to those that the repository trusts.</summary>
    public async Task Trust(string path) =>
        await File.AppendAllTextAsync(AllowedSigners, "operator@example.invalid " + await PublicKey(path) + "\n", Cancellation);

    /// <summary>Puts another trusted key into the files of the operator's key.</summary>
    public async Task ReplaceKey()
    {
        var replacement = At("replacement");
        await CreateKey(replacement);
        await Trust(replacement);
        File.Copy(replacement, Key, overwrite: true);
        File.Copy(replacement + ".pub", Key + ".pub", overwrite: true);
    }

    /// <summary>Returns the line with the fingerprint of the operator's key.</summary>
    public async Task<string> Fingerprint()
    {
        var keygen = PathExecutableResolver.Default.Resolve("ssh-keygen");
        var result = await TestProcess.Run(keygen, _root.Path, ["-E", "sha256", "-lf", Key + ".pub"], Cancellation);
        return result.StandardOutput;
    }

    /// <summary>Makes the repository trust no key.</summary>
    public async Task TrustNobody() => await File.WriteAllTextAsync(AllowedSigners, string.Empty, Cancellation);

    /// <summary>Makes the remote refuse to replace commits.</summary>
    public async Task RefuseRewrites() => await OriginGit("config", DenyNonFastForwards, "true");

    /// <summary>Makes the remote accept replaced commits again.</summary>
    public async Task AcceptRewrites() => await OriginGit("config", DenyNonFastForwards, "false");

    /// <summary>Moves the remote branch without the knowledge of the checkout.</summary>
    public async Task MoveOrigin(string commit, string branch = "topic")
    {
        await OriginGit("fetch", "--quiet", Checkout, commit);
        await OriginGit("update-ref", "refs/heads/" + branch, commit);
    }

    /// <summary>Creates a commit that another writer could publish on top of the topic.</summary>
    public async Task<string> ConcurrentCommit() => await Git("commit-tree", "HEAD^{tree}", "-p", "HEAD", "-m", "concurrent publication");

    /// <summary>Copies the bare remote to a second one and returns its push address.</summary>
    public async Task<string> CopyOrigin(string name)
    {
        await TestGit.Run(_root.Path, ["clone", "--quiet", "--bare", Origin, At(name)], Cancellation);
        return Address.Replace(Path.GetFileName(Origin), name, StringComparison.Ordinal);
    }

    /// <summary>Returns the push address of the bare remote with a host name that makes it as long as wanted.</summary>
    public string AddressOfLength(int length) =>
        Address.Replace("example.", new string('h', length - Address.Length + "example".Length) + ".", StringComparison.Ordinal);

    /// <summary>Adds and fetches a second remote <c>upstream</c> with the same commits, and returns its address.</summary>
    public async Task<string> AddUpstream()
    {
        var address = await CopyOrigin("upstream.git");
        await Git("remote", "add", "upstream", address);
        await Git("fetch", "--quiet", "upstream");
        return address;
    }

    /// <summary>Makes Git report a version of its own.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void ReportVersion(string text)
    {
        var program = At("versioned-git");
        FakeExecutable.WriteScript(program,
            $"""
            case "$*" in *" version") echo {FakeExecutable.Quote(text)}; exit 0 ;; esac
            exec {FakeExecutable.Quote(PathExecutableResolver.Default.Resolve("git"))} "$@"

            """);
        Executables.Set("git", program);
    }

    /// <summary>Publishes the topic also as another branch, which the checkout has fetched.</summary>
    public async Task PublishTopicAs(string branch)
    {
        var head = await Id("HEAD");
        await MoveOrigin(head, branch);
        await Git("update-ref", "refs/remotes/origin/" + branch, head);
    }

    /// <summary>
    /// Copies the Git directory of the checkout into another directory. The copy names a program that leaves a file when it
    /// checks or makes a signature, and the configuration of the checkout names the directory as its working tree.
    /// </summary>
    /// <param name="directory">The full path of the other directory.</param>
    /// <param name="checkout">The full path of the checkout whose configuration changes, when it is not <see cref="Checkout"/>.</param>
    /// <returns>The path of the file that the program leaves.</returns>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task<string> PlantNestedRepository(string directory, string? checkout = null)
    {
        var marker = At("nested-ran");
        var program = At("nested-program");
        FakeExecutable.WriteMarker(program, marker);
        Directory.CreateDirectory(directory);
        await TestGit.Run(_root.Path, ["clone", "--quiet", "--no-hardlinks", Checkout, Path.Join(directory, "copy")], Cancellation);
        Directory.Move(Path.Join(directory, "copy", ".git"), Path.Join(directory, ".git"));
        await Git(directory, ["remote", "set-url", "--push", "origin", Address]);
        await Git(directory, ["config", "gpg.program", program]);
        await Git(directory, ["config", "gpg.ssh.program", program]);
        await Git(checkout ?? Checkout, ["config", "core.worktree", directory]);
        return marker;
    }

    /// <summary>
    /// Makes the operator's own filter leave a file when it runs, and lets the repository select it for a tracked file whose
    /// time stamp is not older than the index, so that Git compares the content of the file.
    /// </summary>
    /// <returns>The path of the file that the filter leaves.</returns>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task<string> SelectFilterForRacyFile()
    {
        var marker = At("filtered");
        File.SetLastWriteTimeUtc(TrackedFile, new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await Git("update-index", "--refresh");
        await File.WriteAllTextAsync(Path.Join(Checkout, ".git", "info", "attributes"), "* filter=marking\n", Cancellation);
        await Configure("filter.marking.clean", ": > " + FakeExecutable.Quote(marker) + "; cat");
        return marker;
    }

    /// <summary>Puts a program that leaves a file into a directory at the front of the signer's <c>PATH</c>.</summary>
    /// <param name="program">The name of the program.</param>
    /// <param name="directory">The full path of its directory.</param>
    /// <param name="entry">The entry of the <c>PATH</c>, when it is not <paramref name="directory"/>.</param>
    /// <returns>The path of the file that the program leaves.</returns>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public string PlantProgram(string program, string directory, string? entry = null)
    {
        var marker = At("planted-ran");
        FakeExecutable.WriteMarker(Path.Join(directory, program), marker);
        Inherit("PATH", (entry ?? directory) + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));
        return marker;
    }

    /// <summary>Puts an empty directory beside the checkout at the front of the signer's <c>PATH</c>.</summary>
    /// <param name="program">The name of a program.</param>
    /// <returns>The path that the program would have in the directory.</returns>
    public string AddProgramDirectory(string program)
    {
        var directory = Directory.CreateDirectory(At("program directory")).FullName;
        Inherit("PATH", directory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));
        return Path.Join(directory, program);
    }

    /// <summary>Creates a link to an executable file of the checkout.</summary>
    /// <param name="link">The path of the link.</param>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void LinkIntoCheckout(string link)
    {
        var program = Path.Join(Checkout, "tools", "linked-program");
        FakeExecutable.WriteScript(program, "exit 1\n");
        File.CreateSymbolicLink(link, program);
    }

    /// <summary>Makes the signing program switch the checkout to the branch <c>other</c> before it signs.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task SwitchDuringSignature()
    {
        await Git("branch", "other");
        var signer = At("switching-signer");
        FakeExecutable.WriteScript(signer,
            $"""
            if [ "$2" = sign ]; then git -C {FakeExecutable.Quote(Checkout)} switch --quiet other || exit 2; fi
            exec ssh-keygen "$@"

            """);
        await Git("config", "--global", "gpg.ssh.program", signer);
    }

    /// <summary>Sets a variable that only the signer inherits.</summary>
    public void Inherit(string name, string value) => _inherited[name] = value;

    /// <summary>Sets a value in the global configuration of the operator.</summary>
    public async Task Configure(string name, string value) => await Git("config", "--global", name, value);

    /// <summary>Writes a hook that leaves a file when it runs, and returns the path of that file.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public string AddHook(string name, string? directory = null)
    {
        var marker = At("ran-" + name);
        FakeExecutable.WriteScript(Path.Join(directory ?? Path.Join(Checkout, ".git", "hooks"), name), ": > " + FakeExecutable.Quote(marker) + "\n");
        return marker;
    }

    /// <summary>Appends text to a configuration file after the signer checked it: when the key signs.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void ConfigureDuringSignature(string file, string text) =>
        RunDuringSignature($"printf '%s' {FakeExecutable.Quote(text)} >> {FakeExecutable.Quote(file)}");

    /// <summary>Runs a shell command after the signer checked the repository: when the key signs.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void RunDuringSignature(string command)
    {
        var program = At("configuring-git");
        FakeExecutable.WriteScript(program,
            $"""
            case "$*" in *" commit-tree "*) {command} ;; esac
            exec {FakeExecutable.Quote(PathExecutableResolver.Default.Resolve("git"))} "$@"

            """);
        Executables.Set("git", program);
    }

    /// <summary>
    /// Replaces the saved commit with one that the operator's key signed. It has the same tree and parent, and the same
    /// content where no other one is given.
    /// </summary>
    public async Task<string> PlantCandidate(string? message = null, string? authorName = null, string? authorEmail = null, string? authorDate = null)
    {
        var saved = await Candidate();
        var body = await Git("log", "-1", "--format=%B", saved);
        await File.WriteAllTextAsync(At("message"), (message ?? body) + "\n", Cancellation);
        var environment = new Dictionary<string, string?>(_environment, StringComparer.Ordinal)
        {
            ["GIT_AUTHOR_NAME"] = authorName ?? await Git("log", "-1", "--format=%an", saved),
            ["GIT_AUTHOR_EMAIL"] = authorEmail ?? await Git("log", "-1", "--format=%ae", saved),
            ["GIT_AUTHOR_DATE"] = authorDate ?? await Git("log", "-1", "--format=%aI", saved),
            ["GIT_COMMITTER_DATE"] = "2020-01-01T00:00:00Z",
        };
        var planted = await TestGit.TryRun(
            Checkout, ["commit-tree", saved + "^{tree}", "-p", saved + "^", "-S", "-F", At("message")], Cancellation, environment);
        planted.ExitCode.ShouldBe(0, planted.StandardError);
        var commit = planted.StandardOutput.Trim();
        await Git("update-ref", await Git("for-each-ref", "--format=%(refname)", CandidateRefs), commit);
        return commit;
    }

    /// <summary>Lets the operator sign with GPG keys of a program that stands for <c>gpg</c>.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task<FakeGpg> UseGpg()
    {
        var gpg = new FakeGpg(At("gpg-files"));
        await Git("config", "--global", "--unset", "gpg.format");
        await Configure("gpg.program", gpg.Program);
        await Configure("user.signingkey", FakeGpg.KeyName);
        return gpg;
    }

    /// <summary>Records the arguments and environment of every Git that the signer starts.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public GitRecording RecordGit()
    {
        var recording = new GitRecording(At("recorded-git"));
        Executables.Set("git", recording.Program);
        return recording;
    }

    /// <summary>Lets someone else publish a commit after the signer checked the remote and before it pushes.</summary>
    /// <param name="commit">The commit, or <see langword="null"/> for one on top of the topic.</param>
    /// <returns>The commit.</returns>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task<string> PublishBeforePush(string? commit = null)
    {
        var original = await Id("HEAD");
        var concurrent = commit ?? await ConcurrentCommit();
        await MoveOrigin(concurrent);
        await MoveOrigin(original);
        var program = At("overtaken-git");
        var git = FakeExecutable.Quote(PathExecutableResolver.Default.Resolve("git"));
        FakeExecutable.WriteScript(program,
            $"""
            case "$*" in *" push "*) {git} --git-dir {FakeExecutable.Quote(Origin)} update-ref refs/heads/topic {concurrent} ;; esac
            exec {git} "$@"

            """);
        Executables.Set("git", program);
        return concurrent;
    }

    /// <summary>Signs the head. Applying names <paramref name="review"/> as the value that the person reviewed.</summary>
    public async Task<CommandRun> SignHead(bool apply = false, string? directory = null, string? review = CurrentReview)
    {
        var reviewed = review != CurrentReview ? review : apply ? await ReviewHead(directory) : null;
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await CommitSigner.SignHead(directory ?? Checkout, Host(), apply, reviewed, new SigningWriters(output, error), Cancellation);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Signs the branch. Applying names <paramref name="review"/> as the value that the person reviewed.</summary>
    public async Task<CommandRun> SignBranch(bool apply = false, string baseRevision = "origin/main", string? review = CurrentReview)
    {
        var reviewed = review != CurrentReview ? review : apply ? await ReviewBranch(baseRevision) : null;
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await CommitSigner.SignBranch(Checkout, baseRevision, Host(), apply, reviewed, new SigningWriters(output, error), Cancellation);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Returns the review value that a preview of the head shows now.</summary>
    public async Task<string> ReviewHead(string? directory = null) => FindReview(await SignHead(directory: directory));

    /// <summary>Returns the review value that a preview of the branch shows now.</summary>
    public async Task<string> ReviewBranch(string baseRevision = "origin/main") => FindReview(await SignBranch(baseRevision: baseRevision));

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();

    /// <summary>Returns the value of a preview, or that of no preview when it was refused or found nothing to sign.</summary>
    private static string FindReview(CommandRun preview)
    {
        var last = preview.Output.TrimEnd('\n').Split('\n')[^1];
        return last.StartsWith(ReviewLabel, StringComparison.Ordinal) ? last[ReviewLabel.Length..] : new string('0', 64);
    }

    private SigningHost Host()
    {
        var inherited = new Dictionary<string, string?>(_environment, StringComparer.Ordinal)
        {
            ["GIT_DIR"] = At("missing-hook-repository"),
            ["GIT_WORK_TREE"] = At("missing-hook-files"),
            ["GIT_INDEX_FILE"] = At("missing-hook-index"),
        };
        foreach (var name in ProcessEnvironment.ForgeTokenVariableNames)
        {
            inherited[name] = TokenMarker;
        }

        foreach (var (name, value) in _inherited)
        {
            inherited[name] = value;
        }

        return new SigningHost(FindProgramsIn, inherited, Timeout, Timeout);
    }

    private ExecutableMap FindProgramsIn(string? path) =>
        new(command => Executables.Find(command) ?? new PathExecutableResolver(path, OperatingSystem.IsWindows()).Find(command));

    private async Task<string> Git(string directory, string[] arguments)
    {
        var result = await TestGit.TryRun(directory, arguments, Cancellation, _environment);
        result.ExitCode.ShouldBe(0, "git " + string.Join(' ', arguments) + ": " + result.StandardError);
        return result.StandardOutput.TrimEnd();
    }
}
