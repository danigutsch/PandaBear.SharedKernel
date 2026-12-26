using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Runs Git in the checkout of the person who signs, and never repeats what Git wrote in a message.</summary>
/// <param name="host">Starts Git.</param>
/// <param name="directory">The top directory of the checkout.</param>
internal sealed class SigningGit(SigningHost host, string directory)
{
    private static readonly string[] FixedSettings =
        ["-c", "i18n.commitEncoding=UTF-8", "-c", "i18n.logOutputEncoding=UTF-8", "-c", "log.showSignature=false"];

    /// <summary>Gets the top directory of the checkout.</summary>
    public string Directory => directory;

    /// <summary>Finds the checkout that contains <paramref name="directory"/>.</summary>
    /// <exception cref="InvalidOperationException">The directory is not in a checkout.</exception>
    public static async Task<SigningGit> Open(SigningHost host, string directory, CancellationToken cancellationToken)
    {
        var top = await new SigningGit(host, directory).Read(["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false);
        return new SigningGit(host, Path.GetFullPath(top));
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

    /// <summary>Runs a local command and returns its output without the last line break.</summary>
    /// <exception cref="InvalidOperationException">The command failed.</exception>
    public async Task<string> Read(string[] arguments, CancellationToken cancellationToken) =>
        Text(arguments[0], await Query(arguments, cancellationToken).ConfigureAwait(false));

    /// <summary>Runs a command that can wait for the person or for a server, and returns its output without the last line break.</summary>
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
        return Text(arguments[0], result);
    }

    /// <summary>Returns the id of the commit that a revision names.</summary>
    /// <exception cref="InvalidOperationException">The revision names no commit.</exception>
    public async Task<string> ReadCommit(string revision, CancellationToken cancellationToken)
    {
        var id = await Read(["rev-parse", "--verify", "--end-of-options", revision + "^{commit}"], cancellationToken).ConfigureAwait(false);
        return id.Length is 40 or 64 && id.All(char.IsAsciiHexDigit) ? id : throw new InvalidOperationException("Git returned an invalid commit id.");
    }

    /// <summary>Returns the commit of a complete reference name, or <see langword="null"/> when it does not exist.</summary>
    public async Task<string?> FindReference(string name, CancellationToken cancellationToken)
    {
        var result = await Query(["show-ref", "--verify", "--hash", name], cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? Text("show-ref", result) : null;
    }

    /// <summary>Returns the complete name of the branch that is checked out.</summary>
    /// <exception cref="InvalidOperationException">No branch is checked out.</exception>
    public async Task<string> ReadBranch(CancellationToken cancellationToken)
    {
        var result = await Query(["symbolic-ref", "--quiet", "HEAD"], cancellationToken).ConfigureAwait(false);
        var branch = result.ExitCode == 0 ? Text("symbolic-ref", result) : string.Empty;
        if (!branch.StartsWith("refs/heads/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Check out the local branch to sign.");
        }

        await RequireReferenceName(branch, cancellationToken).ConfigureAwait(false);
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

    /// <summary>Refuses to continue when another branch was checked out while the key signed.</summary>
    /// <exception cref="InvalidOperationException">Another branch is checked out.</exception>
    public async Task RequireCheckout(string branch, CancellationToken cancellationToken)
    {
        var result = await Query(["symbolic-ref", "--quiet", "HEAD"], cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0 || Text("symbolic-ref", result) != branch)
        {
            throw new InvalidOperationException($"The checkout switched away from {branch} during signing. Inspect that branch before you retry.");
        }
    }

    /// <summary>Returns whether the configuration of the person trusts the signature of a commit.</summary>
    public async Task<bool> Trusts(string commit, CancellationToken cancellationToken) =>
        await Succeeds(["verify-commit", commit], cancellationToken).ConfigureAwait(false);

    /// <summary>Creates a signed commit that no reference names yet.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="parent">The parent.</param>
    /// <param name="message">The message.</param>
    /// <param name="author">The name, address and date of the author, or <see langword="null"/> for the person who signs.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The key could not sign, or the repository does not trust the signature.</exception>
    public async Task<string> Sign(string tree, string parent, string message, string[]? author, CancellationToken cancellationToken)
    {
        var start = Describe(["commit-tree", tree, "-p", parent, "-S", "-F", "-"]);
        if (author is [var name, var email, var date])
        {
            start.Environment["GIT_AUTHOR_NAME"] = name;
            start.Environment["GIT_AUTHOR_EMAIL"] = email;
            start.Environment["GIT_AUTHOR_DATE"] = date;
        }

        var result = await host.Run(start, Encoding.UTF8.GetBytes(message), interactive: true, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException("Git could not sign the commit with the configured key.");
        }

        var commit = await ReadCommit(Text("commit-tree", result), cancellationToken).ConfigureAwait(false);
        return await Trusts(commit, cancellationToken).ConfigureAwait(false)
            ? commit
            : throw new InvalidOperationException("The new signature failed the trust check of the repository.");
    }

    private static string Text(string command, CapturedProcessOutput result) => result.ExitCode == 0
        ? Encoding.UTF8.GetString(result.StandardOutput.Span).TrimEnd('\r', '\n')
        : throw new InvalidOperationException($"Git {command} failed in the selected checkout.");

    private ProcessStartInfo Describe(string[] arguments)
    {
        var start = host.Describe("git", directory, [.. FixedSettings, .. arguments]);
        start.Environment["GIT_NO_REPLACE_OBJECTS"] = "1";
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        return start;
    }
}
