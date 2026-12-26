using System.Text;

namespace SharedKernel.Repositories;

/// <summary>The signing key that the Git configuration of the person selects.</summary>
internal sealed class SelectedSigningKey
{
    private readonly SigningHost _host;
    private readonly SigningGit _git;

    private SelectedSigningKey(SigningHost host, SigningGit git, string value, bool isSsh)
    {
        _host = host;
        _git = git;
        Value = value;
        IsSsh = isSsh;
    }

    /// <summary>Gets the value of <c>user.signingkey</c>, which is never written out.</summary>
    public string Value { get; }

    /// <summary>Gets whether it is an SSH key.</summary>
    public bool IsSsh { get; }

    /// <summary>Reads the configuration.</summary>
    /// <exception cref="InvalidOperationException">No key is configured.</exception>
    public static async Task<SelectedSigningKey> Read(SigningHost host, SigningGit git, CancellationToken cancellationToken)
    {
        var value = await ReadSetting(git, ["config", "--get", "user.signingkey"], cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException("Set user.signingkey in your Git configuration first.");
        }

        var format = await ReadSetting(git, ["config", "--get", "gpg.format"], cancellationToken).ConfigureAwait(false);
        return new SelectedSigningKey(host, git, value, format.Equals("ssh", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Returns whether this key made the signature of a commit.</summary>
    public async Task<bool> Signed(string commit, CancellationToken cancellationToken)
    {
        var fingerprint = await _git.Read(["log", "-1", "--format=%GF", commit], cancellationToken).ConfigureAwait(false);
        if (fingerprint.Length == 0)
        {
            return false;
        }

        return fingerprint.Equals(Value, StringComparison.OrdinalIgnoreCase)
            || (IsSsh && fingerprint == await ReadFingerprint(cancellationToken).ConfigureAwait(false));
    }

    private static async Task<string> ReadSetting(SigningGit git, string[] arguments, CancellationToken cancellationToken)
    {
        var result = await git.Query(arguments, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? Encoding.UTF8.GetString(result.StandardOutput.Span).Trim() : string.Empty;
    }

    private string? FindLiteral()
    {
        const string marker = "key::";
        if (Value.StartsWith(marker, StringComparison.Ordinal))
        {
            return Value[marker.Length..];
        }

        return Value.StartsWith("ssh-", StringComparison.Ordinal) ? Value : null;
    }

    private async Task<string?> ReadFingerprint(CancellationToken cancellationToken)
    {
        var literal = FindLiteral();
        var source = "-";
        if (literal is null)
        {
            var path = await _git.Read(["config", "--path", "--get", "user.signingkey"], cancellationToken).ConfigureAwait(false);
            source = Path.GetFullPath(path, _git.Directory);
            if (!File.Exists(source))
            {
                return null;
            }
        }

        var start = _host.Describe("ssh-keygen", _git.Directory, ["-E", "sha256", "-lf", source]);
        var input = literal is null ? [] : Encoding.UTF8.GetBytes(literal + "\n");
        var result = await _host.Run(start, input, interactive: false, cancellationToken).ConfigureAwait(false);
        var fields = Encoding.UTF8.GetString(result.StandardOutput.Span).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return result.ExitCode == 0 && fields is [_, var fingerprint, ..] ? fingerprint : null;
    }
}
