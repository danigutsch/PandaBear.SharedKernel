using System.Diagnostics;
using System.Globalization;

namespace SharedKernel.Repositories;

/// <summary>
/// The one address that a branch is read from and pushed to. Git receives it as a remote of a random name in its
/// environment, so no argument holds it and a change of the configuration during the run cannot redirect the push.
/// </summary>
internal sealed class SigningRemote
{
    private readonly SigningGit _git;
    private readonly string _name = $"signing-{Guid.NewGuid():N}";

    private SigningRemote(SigningGit git, string address)
    {
        _git = git;
        Address = address;
    }

    /// <summary>Gets the address, which holds no credentials.</summary>
    public string Address { get; }

    /// <summary>Reads the push address of a configured remote.</summary>
    /// <exception cref="InvalidOperationException">
    /// There is not exactly one address, it is not an accepted one, or Git would rewrite it to another one.
    /// </exception>
    public static async Task<SigningRemote> Open(SigningGit git, string name, CancellationToken cancellationToken)
    {
        var address = await git.Read(["remote", "get-url", "--push", "--all", "--", name], cancellationToken).ConfigureAwait(false);
        if (address.Length == 0 || address.Contains('\n', StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The upstream needs exactly one push address.");
        }

        if (!PushAddress.IsAccepted(address))
        {
            throw new InvalidOperationException(
                "The push address of the upstream is refused. Use an https://, ssh:// or host:path address without a password or query, "
                + "and for https also without a user name, and keep credentials in a credential helper.");
        }

        var remote = new SigningRemote(git, address);
        await remote.RequireFinalAddress(cancellationToken).ConfigureAwait(false);
        return remote;
    }

    /// <summary>Returns the tip of a branch, and that of the base when the remote has it.</summary>
    /// <param name="target">The complete name of the branch.</param>
    /// <param name="baseBranch">The complete name of the base on the remote, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The branch is the default branch of the remote or does not exist.</exception>
    public async Task<(string Tip, string? BaseTip)> ReadTips(string target, string? baseBranch, CancellationToken cancellationToken)
    {
        string[] names = baseBranch is null ? ["HEAD", target] : ["HEAD", target, baseBranch];
        var answer = await Ask(["ls-remote", "--symref", "--", _name, .. names], cancellationToken).ConfigureAwait(false);
        var lines = answer.ReplaceLineEndings("\n").Split('\n');
        if (lines.Contains($"ref: {target}\tHEAD", StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The default branch of the remote cannot be replaced.");
        }

        return (FindTip(lines, target) ?? throw new InvalidOperationException("The selected remote branch no longer exists."), FindTip(lines, baseBranch));
    }

    /// <summary>
    /// Replaces the branch with a commit when its tip is still the reviewed one. It first repeats the checks of the
    /// configuration, which can have changed while the key signed.
    /// </summary>
    /// <param name="target">The complete name of the branch.</param>
    /// <param name="commit">The new tip.</param>
    /// <param name="reviewedTip">The tip that the push may replace.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The configuration changed, or the remote did not take the commit.</exception>
    public async Task Push(string target, string commit, string reviewedTip, CancellationToken cancellationToken)
    {
        await SigningConfiguration.RequireOperatorSettings(_git, cancellationToken).ConfigureAwait(false);
        await RequireFinalAddress(cancellationToken).ConfigureAwait(false);
        await Ask(
            ["push", "--no-follow-tags", "--recurse-submodules=no", $"--force-with-lease={target}:{reviewedTip}", "--", _name, $"{commit}:{target}"],
            cancellationToken).ConfigureAwait(false);
    }

    private static string? FindTip(string[] lines, string? name) =>
        Array.Find(lines, line => line.EndsWith("\t" + name, StringComparison.Ordinal))?.Split('\t')[0] is { } tip && SigningGit.IsCommitId(tip) ? tip : null;

    private async Task RequireFinalAddress(CancellationToken cancellationToken)
    {
        if (await Ask(["ls-remote", "--get-url", _name], cancellationToken).ConfigureAwait(false) != Address)
        {
            throw new InvalidOperationException("The Git configuration rewrites the push address again. Set the final address as the push address of the remote.");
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
