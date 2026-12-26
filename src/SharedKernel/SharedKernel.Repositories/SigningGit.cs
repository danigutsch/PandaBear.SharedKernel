using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>
/// Runs Git in the checkout of the person who signs. The commands do not run hook files or a file system monitor, and read no
/// commit graph, graft or replacement that could show other commits than the signed ones. A refusal quotes what a local
/// command wrote to standard error, and never what a command that contacts a server wrote.
/// </summary>
/// <param name="host">Starts Git, and no program of the repository.</param>
/// <param name="directory">The top directory of the checkout.</param>
internal sealed partial class SigningGit(SigningHost host, string directory)
{
    /// <summary>The variable with the number of settings that the environment adds.</summary>
    public const string SettingCount = "GIT_CONFIG_COUNT";

    private const string CommonDirectoryOption = "--git-common-dir";
    private const string CommonDirectoryVariable = "GIT_COMMON_DIR";
    private const int SettingLimit = 1000;
    private const int MaxQuotedLines = 20;
    private const int MaxQuotedLength = 160;

    private static readonly Version MinimumVersion = new(2, 34);

    private static readonly string[] FixedSettings =
    [
        "-c", "i18n.commitEncoding=UTF-8", "-c", "i18n.logOutputEncoding=UTF-8", "-c", "log.showSignature=false",
        "-c", "core.hooksPath=/dev/null", "-c", "core.fsmonitor=false", "-c", "core.commitGraph=false",
        "-c", "advice.graftFileDeprecated=false", "-c", "push.pushOption=",
    ];

    /// <summary>Gets the top directory of the checkout.</summary>
    public string Directory => directory;

    /// <summary>Gets what starts the other programs of the run.</summary>
    public SigningHost Host => host;

    /// <summary>Gets the directories that whoever wrote the commits can write.</summary>
    public required SigningDirectories Directories { get; init; }

    /// <summary>
    /// Gets the Git directory that every call uses, or <see langword="null"/> while it is not known. Without it, each call
    /// would search for a repository again and could find another one than the one that was checked.
    /// </summary>
    private string? GitDirectory { get; init; }

    /// <summary>
    /// Gets the directory with the references, objects and configuration, which a linked worktree shares, or
    /// <see langword="null"/> while it is not known. The configuration and objects stay those of the checked directory when the
    /// file that names it changes; <see cref="RequireCheckout"/> guards the references.
    /// </summary>
    private string? CommonDirectory { get; init; }

    /// <summary>Finds the checkout that contains <paramref name="directory"/> and checks who decides about keys and trust.</summary>
    /// <exception cref="InvalidOperationException">
    /// Git is too old, the directory is not in the working tree of a checkout, the repository is shallow or has a setting that
    /// belongs to the person, or a file of the person's configuration or with the trusted or revoked keys is inside the repository.
    /// </exception>
    public static async Task<SigningGit> Open(SigningHost host, string directory, CancellationToken cancellationToken)
    {
        var around = SigningDirectories.Around(directory);
        SigningGit start = new(host.Restrict(around.IsOutside), directory) { Directories = around };
        RequireVersion(await start.Read(["version"], cancellationToken).ConfigureAwait(false));
        await SigningConfiguration.RequireRepositorySettings(start, cancellationToken).ConfigureAwait(false);
        var paths = await start.Read(
            ["rev-parse", "--path-format=absolute", "--is-inside-work-tree", "--show-toplevel", "--git-dir", CommonDirectoryOption], cancellationToken).ConfigureAwait(false);
        if (paths.ReplaceLineEndings("\n").Split('\n') is not [var isInside, var top, var gitDirectory, var commonDirectory])
        {
            throw new InvalidOperationException("Git returned an invalid checkout.");
        }

        if (isInside != "true")
        {
            throw new InvalidOperationException(
                "The directory is not in the working tree of its own repository. Run the command in that working tree, and check core.worktree in the configuration of the repository.");
        }

        SigningDirectories directories = new(top, gitDirectory, commonDirectory);
        SigningGit git = new(host.Restrict(directories.IsOutside), Path.GetFullPath(top))
        {
            Directories = directories,
            GitDirectory = gitDirectory,
            CommonDirectory = commonDirectory,
        };
        await SigningConfiguration.RequireOperatorSettings(git, cancellationToken).ConfigureAwait(false);
        if (await git.Read(["rev-parse", "--is-shallow-repository"], cancellationToken).ConfigureAwait(false) != "false")
        {
            throw new InvalidOperationException("The repository is shallow, so commits can be hidden from the review. Fetch the full history with git fetch --unshallow first.");
        }

        foreach (var setting in (string[])["gpg.ssh.allowedSignersFile", "gpg.ssh.revocationFile"])
        {
            if (await git.FindSetting(["--type=path", "--get", setting], cancellationToken).ConfigureAwait(false) is { Length: > 0 } path)
            {
                git.Directories.RequireOutside(setting, Path.GetFullPath(path, git.Directory));
            }
        }

        return git;
    }

    /// <summary>Runs a local command and returns its exit code and output.</summary>
    public async Task<CapturedProcessOutput> Query(string[] arguments, CancellationToken cancellationToken, string input = "") =>
        await host.Run(Describe(arguments), Encoding.UTF8.GetBytes(input), interactive: false, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs a local command and returns whether it succeeded.</summary>
    public async Task<bool> Succeeds(string[] arguments, CancellationToken cancellationToken, string input = "")
    {
        var result = await Query(arguments, cancellationToken, input).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    /// <summary>Returns what <c>git config</c> finds, or an empty text.</summary>
    public async Task<string> FindSetting(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await Query(["config", .. arguments], cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 1 ? string.Empty : Text("config", result, isLocal: true);
    }

    /// <summary>
    /// Returns whether the index differs from a commit. The comparison reads no file of the working tree, because Git would
    /// run a filter that the attributes of the repository select.
    /// </summary>
    /// <exception cref="InvalidOperationException">Git cannot compare them.</exception>
    public async Task<bool> HasStagedChanges(string commit, CancellationToken cancellationToken) =>
        await Differs(["diff-index", "--quiet", "--no-ext-diff", "--ignore-submodules=dirty", "--cached", commit, "--"], cancellationToken).ConfigureAwait(false);

    /// <summary>Runs a local command and returns its output without the last line break.</summary>
    /// <exception cref="InvalidOperationException">The command failed.</exception>
    public async Task<string> Read(string[] arguments, CancellationToken cancellationToken) =>
        Text(arguments[0], await Query(arguments, cancellationToken).ConfigureAwait(false), isLocal: true);

    /// <summary>Applies changes of references, all or nothing.</summary>
    /// <param name="updates">The lines for <c>git update-ref --stdin</c>.</param>
    /// <param name="reason">The text for the reference logs.</param>
    /// <param name="refusal">What a failure means.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">A reference has changed.</exception>
    public async Task UpdateReferences(string updates, string reason, string refusal, CancellationToken cancellationToken)
    {
        var result = await Query(["update-ref", "-m", reason, "--stdin"], cancellationToken, updates).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(refusal + Quote(result));
        }
    }

    /// <summary>Runs a command that can contact a server, and returns its output without the last line break.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="input">The standard input.</param>
    /// <param name="configure">Sets variables of the command.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The command failed.</exception>
    public async Task<string> ReadInteractive(string[] arguments, string input, Action<ProcessStartInfo> configure, CancellationToken cancellationToken)
    {
        var start = Describe(arguments);
        configure(start);
        var result = await host.Run(start, Encoding.UTF8.GetBytes(input), interactive: true, cancellationToken).ConfigureAwait(false);
        return Text(arguments[0], result, isLocal: false);
    }

    /// <summary>Returns the id of the tree of a commit.</summary>
    /// <exception cref="InvalidOperationException">Git cannot read the commit.</exception>
    public async Task<string> ReadTree(string commit, CancellationToken cancellationToken) =>
        await Read(["rev-parse", "--verify", commit + "^{tree}"], cancellationToken).ConfigureAwait(false);

    /// <summary>Returns the name and address that a new commit names as its committer.</summary>
    /// <exception cref="InvalidOperationException">The configuration has no identity, or it is too long to review.</exception>
    public async Task<string[]> ReadCommitter(CancellationToken cancellationToken)
    {
        var identity = await Read(["var", "GIT_COMMITTER_IDENT"], cancellationToken).ConfigureAwait(false);
        if (identity.Split('<', '>') is not [var name, var email, _])
        {
            throw new InvalidOperationException("Git returned an invalid committer.");
        }

        string[] committer = [name.TrimEnd(), email];
        SigningPreview.RequireReviewable("committer", $"{committer[0]} <{committer[1]}>");
        return committer;
    }

    /// <summary>Returns the id of the commit that a revision names.</summary>
    /// <exception cref="InvalidOperationException">The revision names no commit.</exception>
    public async Task<string> ReadCommit(string revision, CancellationToken cancellationToken)
    {
        var id = await Read(["rev-parse", "--verify", "--end-of-options", revision + "^{commit}"], cancellationToken).ConfigureAwait(false);
        return IsCommitId(id) ? id : throw new InvalidOperationException("Git returned an invalid commit id.");
    }

    /// <summary>Returns whether a text is a full commit id.</summary>
    public static bool IsCommitId(string text) => text.Length is 40 or 64 && text.All(char.IsAsciiHexDigit);

    /// <summary>Returns the commit of a complete reference name, or <see langword="null"/> when it does not exist.</summary>
    public async Task<string?> FindReference(string name, CancellationToken cancellationToken)
    {
        var result = await Query(["show-ref", "--verify", "--hash", name], cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? Text("show-ref", result, isLocal: true) : null;
    }

    /// <summary>Returns the complete name of the branch that is checked out.</summary>
    /// <exception cref="InvalidOperationException">No branch is checked out, or its name is too long to review.</exception>
    public async Task<string> ReadBranch(CancellationToken cancellationToken)
    {
        var result = await Query(["symbolic-ref", "--quiet", "HEAD"], cancellationToken).ConfigureAwait(false);
        var branch = result.ExitCode == 0 ? Text("symbolic-ref", result, isLocal: true) : string.Empty;
        if (!branch.StartsWith("refs/heads/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Check out the local branch to sign.");
        }

        await RequireReferenceName(branch, cancellationToken).ConfigureAwait(false);
        SigningPreview.RequireReviewable("branch", branch);
        return branch;
    }

    /// <summary>Refuses a name that <c>git check-ref-format</c> refuses.</summary>
    /// <exception cref="InvalidOperationException">The name is not valid.</exception>
    public async Task RequireReferenceName(string name, CancellationToken cancellationToken)
    {
        if (!name.StartsWith("refs/", StringComparison.Ordinal)
            || !await Succeeds(["check-ref-format", name], cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Git does not accept the name of a selected reference.");
        }
    }

    /// <summary>
    /// Refuses to continue when another branch was checked out while the key signed, or when the Git directory names another
    /// common directory by then: Git finds references through that file also when a variable names the directory.
    /// </summary>
    /// <exception cref="InvalidOperationException">Another branch is checked out, or the references belong to another repository.</exception>
    public async Task RequireCheckout(string branch, CancellationToken cancellationToken)
    {
        var start = Describe(["rev-parse", "--path-format=absolute", CommonDirectoryOption]);
        start.Environment.Remove(CommonDirectoryVariable);
        var found = await host.Run(start, ReadOnlyMemory<byte>.Empty, interactive: false, cancellationToken).ConfigureAwait(false);
        if (Text("rev-parse", found, isLocal: true) != CommonDirectory)
        {
            throw new InvalidOperationException("The working tree leads to another repository than the one that was checked. Inspect it before you retry.");
        }

        var result = await Query(["symbolic-ref", "--quiet", "HEAD"], cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0 || Text("symbolic-ref", result, isLocal: true) != branch)
        {
            throw new InvalidOperationException($"The checkout switched away from {branch} during signing. Inspect that branch before you retry.");
        }
    }

    /// <summary>
    /// Returns whether a commit has a good signature of a key that the configuration of the person trusts. A good signature
    /// of a GPG key that nobody certified is not enough, although <c>git verify-commit</c> accepts it by default, and a
    /// stricter <c>gpg.minTrustLevel</c> applies.
    /// </summary>
    public async Task<bool> Trusts(string commit, CancellationToken cancellationToken) =>
        await Succeeds(["verify-commit", commit], cancellationToken).ConfigureAwait(false)
        && await Read(["log", "-1", "--format=%G?", commit], cancellationToken).ConfigureAwait(false) == "G";

    /// <summary>Creates a signed commit that no reference names yet.</summary>
    /// <exception cref="InvalidOperationException">The key could not sign, or the configuration of the person does not trust the signature.</exception>
    public async Task<string> Commit(SigningProposal proposal, CancellationToken cancellationToken)
    {
        await SigningConfiguration.RequireOperatorSettings(this, cancellationToken).ConfigureAwait(false);
        var start = Describe(["commit-tree", proposal.Tree, "-p", proposal.Parent, "-S", "-F", "-"]);
        start.Environment["GIT_COMMITTER_NAME"] = proposal.Committer[0];
        start.Environment["GIT_COMMITTER_EMAIL"] = proposal.Committer[1];
        start.Environment["GIT_AUTHOR_NAME"] = proposal.Author[0];
        start.Environment["GIT_AUTHOR_EMAIL"] = proposal.Author[1];
        if (proposal.Author is [_, _, var date])
        {
            start.Environment["GIT_AUTHOR_DATE"] = date;
        }

        var result = await host.Run(start, Encoding.UTF8.GetBytes(proposal.Message), interactive: true, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException("Git could not sign the commit with the configured key." + Quote(result));
        }

        var commit = await ReadCommit(Text("commit-tree", result, isLocal: true), cancellationToken).ConfigureAwait(false);
        return await Trusts(commit, cancellationToken).ConfigureAwait(false)
            ? commit
            : throw new InvalidOperationException(
                "The new signature failed the trust check. Add the key to the file of gpg.ssh.allowedSignersFile, or certify it in your GPG keyring."
                + Quote(await Query(["verify-commit", commit], cancellationToken).ConfigureAwait(false)));
    }

    private static string Text(string command, CapturedProcessOutput result, bool isLocal) => result.ExitCode == 0
        ? Encoding.UTF8.GetString(result.StandardOutput.Span).TrimEnd('\r', '\n')
        : throw new InvalidOperationException($"Git {command} failed in the selected checkout." + (isLocal ? Quote(result) : string.Empty));

    private static string Quote(CapturedProcessOutput result) => string.Concat(
        result.StandardError.Split('\n', MaxQuotedLines + 1).Take(MaxQuotedLines).Where(static line => !string.IsNullOrWhiteSpace(line))
            .Select(static line => "\n" + SigningPreview.QuoteMarker + (line.Length > MaxQuotedLength ? line[..MaxQuotedLength] + "..." : line)));

    private static void RequireVersion(string text)
    {
        var match = VersionText().Match(text);
        if (!match.Success || new Version(int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture), int.Parse(match.Groups[2].ValueSpan, CultureInfo.InvariantCulture)) < MinimumVersion)
        {
            throw new InvalidOperationException($"Signing needs Git {MinimumVersion} or later.");
        }
    }

    [GeneratedRegex(@"^git version ([0-9]{1,4})\.([0-9]{1,4})(?![0-9])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionText();

    private async Task<bool> Differs(string[] arguments, CancellationToken cancellationToken)
    {
        var result = await Query(arguments, cancellationToken).ConfigureAwait(false);
        return result.ExitCode switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidOperationException($"Git {arguments[0]} failed in the selected checkout." + Quote(result)),
        };
    }

    private ProcessStartInfo Describe(string[] arguments)
    {
        var start = host.Describe("git", directory, [.. FixedSettings, .. arguments]);
        if (start.Environment.TryGetValue(SettingCount, out var count) && !string.IsNullOrEmpty(count)
            && !(int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var settings) && settings < SettingLimit))
        {
            throw new InvalidOperationException($"{SettingCount} must be a number from 0 to {(SettingLimit - 1).ToString(CultureInfo.InvariantCulture)}.");
        }

        if (GitDirectory is not null)
        {
            start.Environment["GIT_DIR"] = GitDirectory;
            start.Environment[CommonDirectoryVariable] = CommonDirectory;
            start.Environment["GIT_WORK_TREE"] = directory;
        }

        start.Environment["GIT_NO_REPLACE_OBJECTS"] = "1";
        start.Environment["GIT_GRAFT_FILE"] = "/dev/null";
        start.Environment["GIT_NO_LAZY_FETCH"] = "1";
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        return start;
    }
}
