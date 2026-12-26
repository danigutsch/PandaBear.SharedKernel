using System.Diagnostics;
using System.Globalization;

namespace SharedKernel.Repositories;

/// <summary>
/// The one address that a branch is read from and pushed to, or that a base is read from. Git receives it
/// as a remote of a random name in its environment, so no argument holds it and a change of the configuration during the run cannot redirect the push.
/// </summary>
internal sealed class SigningRemote
{
    private readonly SigningGit _git;
    private readonly string _name = $"signing-{Guid.NewGuid():N}";
    private readonly string _configuredName;
    private readonly string _kind;

    private SigningRemote(SigningGit git, string configuredName, string kind, string address)
    {
        _git = git;
        _configuredName = configuredName;
        _kind = kind;
        Address = address;
    }

    /// <summary>Gets the address, which holds no credentials.</summary>
    public string Address { get; }

    /// <summary>Reads the push address of a configured remote.</summary>
    /// <exception cref="InvalidOperationException">
    /// There is not exactly one address, it is not an accepted one or too long to review, or Git would rewrite it to another one.
    /// </exception>
    public static async Task<SigningRemote> OpenForPush(SigningGit git, string name, CancellationToken cancellationToken) =>
        await Open(git, name, "push address of the upstream", ["--push"], cancellationToken).ConfigureAwait(false);

    /// <summary>Reads the address that a configured remote fetches from, for a base that is only read there.</summary>
    /// <exception cref="InvalidOperationException">
    /// There is not exactly one address, it is not an accepted one or too long to review, or Git would rewrite it to another one.
    /// </exception>
    public static async Task<SigningRemote> OpenForFetch(SigningGit git, string name, CancellationToken cancellationToken) =>
        await Open(git, name, $"address of the remote {name}", [], cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Returns the tips of a branch, of the base and of the default branch, or <see langword="null"/> for one that the remote does not have.
    /// </summary>
    /// <param name="target">The complete name of the branch.</param>
    /// <param name="baseBranch">The complete name of the base on the remote, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">
    /// The branch is the default branch of the remote, or it would become that, because the remote has none yet.
    /// </exception>
    public async Task<(string? Tip, string? BaseTip, string? DefaultTip)> ReadTips(string target, string? baseBranch, CancellationToken cancellationToken)
    {
        var lines = await List(baseBranch is null ? ["HEAD", target] : ["HEAD", target, baseBranch], cancellationToken).ConfigureAwait(false);
        if (lines.Contains($"ref: {target}\tHEAD", StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The default branch of the remote cannot be replaced.");
        }

        string[] commits = [.. lines.Where(static line => !line.StartsWith("ref: ", StringComparison.Ordinal))];
        var tip = FindTip(lines, target);
        if (tip is null && !Array.Exists(lines, static line => line.EndsWith("\tHEAD", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                "The remote has no default branch yet, so a first branch would become the default. Publish the default branch first.");
        }

        return (tip, FindTip(commits, baseBranch), FindTip(commits, "HEAD"));
    }

    /// <summary>Returns the tip of a branch, or <see langword="null"/> when the remote does not have it.</summary>
    /// <exception cref="InvalidOperationException">The remote did not answer.</exception>
    public async Task<string?> ReadTip(string branch, CancellationToken cancellationToken) =>
        FindTip(await List([branch], cancellationToken).ConfigureAwait(false), branch);

    /// <summary>Returns whether the configured remote fetches from another address than this one, such as when it pushes to a fork.</summary>
    /// <exception cref="InvalidOperationException">Git cannot read the remote.</exception>
    public async Task<bool> IsNotFetched(CancellationToken cancellationToken) =>
        await _git.Read(["remote", "get-url", "--all", "--", _configuredName], cancellationToken).ConfigureAwait(false) != Address;

    /// <summary>
    /// Replaces the branch with a commit when its tip is still the reviewed one, or creates it when it still does not exist.
    /// It first repeats the checks of the configuration, which can have changed while the key signed.
    /// </summary>
    /// <param name="target">The complete name of the branch.</param>
    /// <param name="commit">The new tip.</param>
    /// <param name="reviewedTip">The tip that the push may replace, or <see langword="null"/> when the push must create the branch.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The configuration changed, or the remote did not take the commit.</exception>
    public async Task Push(string target, string commit, string? reviewedTip, CancellationToken cancellationToken)
    {
        await SigningConfiguration.RequireOperatorSettings(_git, cancellationToken).ConfigureAwait(false);
        await RequireFinalAddress(cancellationToken).ConfigureAwait(false);
        await Ask(
            ["push", "--no-follow-tags", "--recurse-submodules=no", $"--force-with-lease={target}:{reviewedTip}", "--", _name, $"{commit}:{target}"],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the commit of the line with exactly the name, or <see langword="null"/> when no line or no name matches.</summary>
    /// <exception cref="InvalidOperationException">The line has no commit id.</exception>
    internal static string? FindTip(string[] lines, string? name)
    {
        if (name is null || lines.Select(static line => line.Split('\t')).FirstOrDefault(fields => fields is [_, var found] && found == name) is not [var tip, _])
        {
            return null;
        }

        return SigningGit.IsCommitId(tip) ? tip : throw new InvalidOperationException("The remote returned an invalid commit id.");
    }

    private static async Task<SigningRemote> Open(SigningGit git, string name, string kind, string[] options, CancellationToken cancellationToken)
    {
        var address = await git.Read(["remote", "get-url", .. options, "--all", "--", name], cancellationToken).ConfigureAwait(false);
        if (address.Length == 0 || address.Contains('\n', StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"There must be exactly one {kind}.");
        }

        if (!PushAddress.IsAccepted(address))
        {
            throw new InvalidOperationException(
                $"The {kind} is refused. Use an https://, ssh:// or host:path address without a password or query and with a user name of at most 64 characters, "
                + "and for https without a user name, and keep credentials in a credential helper.");
        }

        SigningPreview.RequireReviewable(kind, address);
        var remote = new SigningRemote(git, name, kind, address);
        await remote.RequireFinalAddress(cancellationToken).ConfigureAwait(false);
        return remote;
    }

    private async Task<string[]> List(string[] names, CancellationToken cancellationToken)
    {
        var answer = await Ask(["ls-remote", "--symref", "--", _name, .. names], cancellationToken).ConfigureAwait(false);
        return [.. answer.Split('\n').Select(static line => line.TrimEnd('\r'))];
    }

    private async Task RequireFinalAddress(CancellationToken cancellationToken)
    {
        if (await Ask(["ls-remote", "--get-url", _name], cancellationToken).ConfigureAwait(false) != Address)
        {
            throw new InvalidOperationException($"The Git configuration rewrites the {_kind} again. Set the final address in the configuration of the remote.");
        }
    }

    private async Task<string> Ask(string[] arguments, CancellationToken cancellationToken) =>
        await _git.ReadInteractive(arguments, string.Empty, Configure, cancellationToken).ConfigureAwait(false);

    private void Configure(ProcessStartInfo start)
    {
        var count = start.Environment.TryGetValue(SigningGit.SettingCount, out var text) && !string.IsNullOrEmpty(text)
            ? int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture)
            : 0;
        foreach (var setting in (string[])["url", "pushurl"])
        {
            start.Environment[string.Create(CultureInfo.InvariantCulture, $"GIT_CONFIG_KEY_{count}")] = $"remote.{_name}.{setting}";
            start.Environment[string.Create(CultureInfo.InvariantCulture, $"GIT_CONFIG_VALUE_{count}")] = Address;
            count++;
        }

        start.Environment[SigningGit.SettingCount] = count.ToString(CultureInfo.InvariantCulture);
    }
}
