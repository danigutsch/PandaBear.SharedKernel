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
    /// There is not exactly one address, it could hold credentials, or Git would rewrite it to another one.
    /// </exception>
    public static async Task<SigningRemote> Open(SigningGit git, string name, CancellationToken cancellationToken)
    {
        var address = await git.Read(["remote", "get-url", "--push", "--all", "--", name], cancellationToken).ConfigureAwait(false);
        if (address.Length == 0 || address.Contains('\n', StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The upstream needs exactly one push address.");
        }

        if (!PushAddress.IsWithoutCredentials(address))
        {
            throw new InvalidOperationException(
                "The push address of the upstream is refused, because it could hold credentials or is not a path, host:path, ssh, https, http, git or file address. "
                + "Remove the user name, password and query, and use a credential helper.");
        }

        var remote = new SigningRemote(git, address);
        return await remote.Ask(["ls-remote", "--get-url", remote._name], cancellationToken).ConfigureAwait(false) == address
            ? remote
            : throw new InvalidOperationException("The Git configuration rewrites the push address more than once. Set the final address as the push address of the remote.");
    }

    /// <summary>Returns the tip of a branch.</summary>
    /// <param name="target">The complete name of the branch.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The branch is the default branch of the remote or does not exist.</exception>
    public async Task<string> ReadTip(string target, CancellationToken cancellationToken)
    {
        var answer = await Ask(["ls-remote", "--symref", "--", _name, "HEAD", target], cancellationToken).ConfigureAwait(false);
        var lines = answer.ReplaceLineEndings("\n").Split('\n');
        if (lines.Contains($"ref: {target}\tHEAD", StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The default branch of the remote cannot be replaced.");
        }

        var tip = Array.Find(lines, line => line.EndsWith("\t" + target, StringComparison.Ordinal))?.Split('\t')[0];
        return tip is { Length: 40 or 64 } && tip.All(char.IsAsciiHexDigit)
            ? tip
            : throw new InvalidOperationException("The selected remote branch no longer exists.");
    }

    /// <summary>Replaces the branch with a commit when its tip is still the reviewed one.</summary>
    /// <param name="target">The complete name of the branch.</param>
    /// <param name="commit">The new tip.</param>
    /// <param name="reviewedTip">The tip that the push may replace.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The remote did not take the commit.</exception>
    public async Task Push(string target, string commit, string reviewedTip, CancellationToken cancellationToken) =>
        await Ask(
            ["push", "--no-follow-tags", "--recurse-submodules=no", $"--force-with-lease={target}:{reviewedTip}", "--", _name, $"{commit}:{target}"],
            cancellationToken).ConfigureAwait(false);

    private async Task<string> Ask(string[] arguments, CancellationToken cancellationToken) =>
        await _git.ReadInteractive(arguments, string.Empty, Configure, cancellationToken).ConfigureAwait(false);

    private void Configure(ProcessStartInfo start)
    {
        const string countName = "GIT_CONFIG_COUNT";
        var count = 0;
        if (start.Environment.TryGetValue(countName, out var text) && !string.IsNullOrEmpty(text)
            && !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count))
        {
            throw new InvalidOperationException($"{countName} is not a number.");
        }

        foreach (var setting in (string[])["url", "pushurl"])
        {
            start.Environment[string.Create(CultureInfo.InvariantCulture, $"GIT_CONFIG_KEY_{count}")] = $"remote.{_name}.{setting}";
            start.Environment[string.Create(CultureInfo.InvariantCulture, $"GIT_CONFIG_VALUE_{count}")] = Address;
            count++;
        }

        start.Environment[countName] = count.ToString(CultureInfo.InvariantCulture);
    }
}
