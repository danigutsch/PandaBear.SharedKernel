using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.Processes;

namespace SharedKernel.Forge;

/// <summary>Reads the forge and the repository of a clone from the URL of one of its Git remotes.</summary>
public static partial class GitRemoteAddress
{
    private const string Advice = "so the forge cannot be read from it. Pass --forge and --repository.";

    /// <summary>Reads the one URL of <paramref name="remote"/> in the clone at <paramref name="root"/>.</summary>
    /// <param name="askGit">Runs one short <c>git</c> call with the given standard input, such as <see cref="GitQuery.Run"/>.</param>
    /// <param name="root">A directory of the clone.</param>
    /// <param name="remote">The name of the remote, such as <c>origin</c>.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The address of the forge and the <c>owner/name</c> of the repository.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="askGit"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">
    /// The remote has no single URL, or its URL has another form than <c>https://host/owner/name</c>, <c>ssh://host/owner/name</c> or <c>host:owner/name</c>. The message names the remote
    /// and the two options, and never the URL, which may hold user information.
    /// </exception>
    public static async Task<(Uri Forgejo, string Repository)> Read(Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<CapturedProcessOutput>> askGit, string root, string remote, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(askGit);
        var answer = await askGit(GitStartInfo.Create(root, ["remote", "get-url", "--all", "--", remote]), ReadOnlyMemory<byte>.Empty, ct).ConfigureAwait(false);
        var urls = Encoding.UTF8.GetString(answer.StandardOutput.Span).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (answer.ExitCode != 0 || urls is not [var url])
        {
            throw new InvalidDataException($"The Git remote '{remote}' has no single URL, {Advice}");
        }

        return TryParse(url, out var forgejo, out var repository)
            ? (forgejo, repository)
            : throw new InvalidDataException($"The URL of the Git remote '{remote}' is not https://host/owner/name, ssh://host/owner/name or host:owner/name, {Advice}");
    }

    /// <summary>
    /// Reads <c>https://host[:port]/owner/name</c>, <c>ssh://[user@]host[:port]/owner/name</c> and
    /// <c>[user@]host:owner/name</c>, each with or without <c>.git</c>. The forge is <c>https://host</c>: the port of an
    /// HTTPS URL is kept, and the port of an SSH URL is dropped, because it says nothing about HTTPS.
    /// </summary>
    private static bool TryParse(string url, [NotNullWhen(true)] out Uri? forgejo, [NotNullWhen(true)] out string? repository)
    {
        forgejo = null;
        repository = null;
        var match = Https().Match(url);
        var port = match.Groups["port"].Value;
        if (!match.Success)
        {
            match = Ssh().Match(url);
            port = string.Empty;
        }

        if (!match.Success)
        {
            match = HostAndPath().Match(url);
        }

        var path = match.Groups["path"].Value.TrimEnd('/');
        path = path.EndsWith(".git", StringComparison.Ordinal) ? path[..^4] : path;
        if (!match.Success
            || !RepositoryName.TryParse(path, out _, out _)
            || !Uri.TryCreate($"https://{match.Groups["host"].Value}{port}", UriKind.Absolute, out forgejo))
        {
            forgejo = null;
            return false;
        }

        repository = path;
        return true;
    }

    [GeneratedRegex(@"\Ahttps://(?:[^/@:]+@)?(?<host>[A-Za-z0-9][A-Za-z0-9.-]*|\[[0-9A-Fa-f:.]+\])(?<port>:[0-9]{1,5})?/(?<path>[^?#]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Https();

    [GeneratedRegex(@"\Assh://(?:[^/@:]+@)?(?<host>[A-Za-z0-9][A-Za-z0-9.-]*|\[[0-9A-Fa-f:.]+\])(?::[0-9]{1,5})?/(?<path>[^?#]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Ssh();

    // WHY: a host of at least two characters, so that a Windows path such as C:/work/project is not a host and a path.
    [GeneratedRegex(@"\A(?:[^/@:]+@)?(?<host>[A-Za-z0-9][A-Za-z0-9.-]+):(?<path>[^/:?#][^:?#]*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostAndPath();
}
