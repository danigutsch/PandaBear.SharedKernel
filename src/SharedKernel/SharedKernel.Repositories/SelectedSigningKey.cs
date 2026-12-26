using System.Text;

namespace SharedKernel.Repositories;

/// <summary>The signing key that the Git configuration of the person selects.</summary>
internal sealed class SelectedSigningKey
{
    private const string Setting = "user.signingkey";
    private readonly SigningGit _git;
    private readonly bool _isSsh;

    private SelectedSigningKey(SigningGit git, string value, bool isSsh, string fingerprint)
    {
        _git = git;
        _isSsh = isSsh;
        Value = value;
        Fingerprint = fingerprint;
    }

    /// <summary>Gets the value of <c>user.signingkey</c>, which the preview never shows.</summary>
    public string Value { get; }

    /// <summary>Gets the fingerprint of the SSH key, or of the primary GPG key.</summary>
    public string Fingerprint { get; }

    /// <summary>Gets the value of <c>gpg.format</c> that makes signatures of this kind.</summary>
    public string Format => _isSsh ? "ssh" : "openpgp";

    /// <summary>Reads the configuration and finds the key.</summary>
    /// <exception cref="InvalidOperationException">No usable key is configured, or it is a file inside the repository.</exception>
    public static async Task<SelectedSigningKey> Read(SigningGit git, CancellationToken cancellationToken)
    {
        var value = await git.FindSetting(["--get", Setting], cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Set {Setting} in your Git configuration first.");
        }

        var format = await git.FindSetting(["--get", "gpg.format"], cancellationToken).ConfigureAwait(false);
        return format switch
        {
            "ssh" => new SelectedSigningKey(git, value, isSsh: true, await ReadSshFingerprint(git, value, cancellationToken).ConfigureAwait(false)),
            "" or "openpgp" => new SelectedSigningKey(git, value, isSsh: false, await ReadGpgFingerprint(git, value, cancellationToken).ConfigureAwait(false)),
            _ => throw new InvalidOperationException("gpg.format must be ssh or openpgp, because the key of another format cannot be compared with a signature."),
        };
    }

    /// <summary>Creates the proposed commit, signed with this key. No reference names it yet.</summary>
    /// <exception cref="InvalidOperationException">
    /// The key could not sign, the signature is not trusted or is of another key, or the commit is not the proposed one.
    /// </exception>
    public async Task<string> Sign(SigningProposal proposal, CancellationToken cancellationToken)
    {
        var commit = await _git.Commit(proposal, cancellationToken).ConfigureAwait(false);
        if (!await proposal.IsContentOf(_git, commit, cancellationToken).ConfigureAwait(false)
            || !await proposal.HasCommitterOf(_git, commit, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Git created another commit than the proposed one. It is not used.");
        }

        return await Signed(commit, cancellationToken).ConfigureAwait(false)
            ? commit
            : throw new InvalidOperationException("The new signature does not match the configured signing key.");
    }

    /// <summary>Returns whether this key made the signature of a commit.</summary>
    public async Task<bool> Signed(string commit, CancellationToken cancellationToken) =>
        await _git.Read(["log", "-1", _isSsh ? "--format=%GF" : "--format=%GP", commit], cancellationToken).ConfigureAwait(false) == Fingerprint;

    private static async Task<string> ReadSshFingerprint(SigningGit git, string value, CancellationToken cancellationToken)
    {
        var literal = FindLiteral(value);
        var source = "-";
        if (literal is null)
        {
            var path = await git.FindSetting(["--type=path", "--get", Setting], cancellationToken).ConfigureAwait(false);
            source = Path.GetFullPath(path, git.Directory);
            git.Directories.RequireOutside(Setting, source);
        }

        var start = git.Host.Describe("ssh-keygen", git.Directory, ["-E", "sha256", "-lf", source]);
        var input = literal is null ? [] : Encoding.UTF8.GetBytes(literal + "\n");
        var result = await git.Host.Run(start, input, interactive: false, cancellationToken).ConfigureAwait(false);
        var fields = Encoding.UTF8.GetString(result.StandardOutput.Span).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return result.ExitCode == 0 && fields is [_, var fingerprint, ..]
            ? fingerprint
            : throw new InvalidOperationException($"ssh-keygen cannot read the key of {Setting}, so it could not sign.");
    }

    private static string? FindLiteral(string value)
    {
        const string marker = "key::";
        if (value.StartsWith(marker, StringComparison.Ordinal))
        {
            return value[marker.Length..];
        }

        return value.StartsWith("ssh-", StringComparison.Ordinal) ? value : null;
    }

    private static async Task<string> ReadGpgFingerprint(SigningGit git, string value, CancellationToken cancellationToken)
    {
        var programs = await git.FindSetting(["--type=path", "--get-regexp", @"^gpg\.(openpgp\.)?program$"], cancellationToken).ConfigureAwait(false);
        var program = programs.Split('\n')[^1].Split(' ', 2) is [_, var configured] ? configured : "gpg";
        var start = git.Host.Describe(program, git.Directory, ["--batch", "--no-tty", "--with-colons", "--list-secret-keys", "--", value.TrimEnd('!')]);
        var result = await git.Host.Run(start, ReadOnlyMemory<byte>.Empty, interactive: false, cancellationToken).ConfigureAwait(false);
        var records = Encoding.UTF8.GetString(result.StandardOutput.Span).Split('\n').Select(static line => line.TrimEnd('\r').Split(':')).ToArray();
        var primaries = records.Index()
            .Where(static record => record.Item[0] == "sec")
            .Select(record => records.Skip(record.Index).FirstOrDefault(static next => next is ["fpr", ..] && next.Length > 9)?[9])
            .ToArray();
        return result.ExitCode == 0 && primaries is [{ Length: 40 or 64 } primary] && primary.All(char.IsAsciiHexDigit)
            ? primary
            : throw new InvalidOperationException($"{Setting} does not select exactly one secret GPG key. Set it to the full fingerprint of your key.");
    }
}
