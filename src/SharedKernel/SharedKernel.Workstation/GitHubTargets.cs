namespace SharedKernel.Workstation;

/// <summary>
/// Decides whether a value names a repository or an address of the declared host. What it cannot classify, it refuses. No message has the
/// value.
/// </summary>
/// <param name="host">The declared host.</param>
internal sealed class GitHubTargets(string host)
{
    private readonly string[] _prefixes = [$"https://{host}/", $"https://api.{host}/", $"ssh://git@{host}/", $"git@{host}:", $"{host}:"];

    /// <summary>Accepts only the declared host.</summary>
    /// <exception cref="InvalidOperationException">The value is another host.</exception>
    public void CheckHost(string value)
    {
        if (value != host)
        {
            throw Foreign();
        }
    }

    /// <summary>Accepts <c>OWNER/REPO</c>, <c>HOST/OWNER/REPO</c>, and an address of a repository, all on the declared host.</summary>
    /// <exception cref="InvalidOperationException">The value is no repository, or one of another host.</exception>
    public void CheckRepository(string value)
    {
        CheckWord(value, isBranchOrPath: false);
        var prefix = Array.Find(_prefixes, candidate => value.StartsWith(candidate, StringComparison.Ordinal)) ?? string.Empty;
        var segments = value[prefix.Length..].Split('/');
        if (segments.Length is not (2 or 3) || !segments.All(IsName))
        {
            throw new InvalidOperationException("The arguments name no GitHub repository where one is expected.");
        }

        if (prefix.Length == 0 && segments.Length == 3)
        {
            CheckHost(segments[0]);
        }
    }

    /// <summary>Refuses a word that the GitHub CLI or git could read as an address or a repository of another host.</summary>
    /// <param name="value">The word.</param>
    /// <param name="isBranchOrPath">Whether the command reads a word with several slashes as a branch or a path, never as a repository.</param>
    /// <exception cref="InvalidOperationException">The word can name another host.</exception>
    public void CheckWord(string value, bool isBranchOrPath)
    {
        if (IsLocal(value))
        {
            return;
        }

        var segments = value.Split('/');
        var isAddress = segments[0].Contains(':', StringComparison.Ordinal);
        if (isAddress
            ? !_prefixes.Any(prefix => value.StartsWith(prefix, StringComparison.Ordinal))
            : segments.Length > 1 && segments[0] != host && IsHost(segments, isBranchOrPath))
        {
            throw Foreign();
        }
    }

    private static bool IsHost(string[] segments, bool isBranchOrPath) =>
        segments[0].Length == 0
        || segments[0].EndsWith(".ghe.com", StringComparison.OrdinalIgnoreCase)
        || segments[0].Equals("github.localhost", StringComparison.OrdinalIgnoreCase)
        || (segments.Length > 2 && (!isBranchOrPath || segments[0].Contains('.', StringComparison.Ordinal)));

    // WHY: A word that starts with two slashes is an address without its scheme.
    private static bool IsLocal(string value) =>
        (value.StartsWith('/', StringComparison.Ordinal) && !value.StartsWith("//", StringComparison.Ordinal))
        || value.StartsWith("./", StringComparison.Ordinal)
        || value.StartsWith("../", StringComparison.Ordinal);

    private static bool IsName(string segment) =>
        segment.Length > 0
        && segment is not ("." or "..")
        && segment[0] != '-'
        && segment.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    private InvalidOperationException Foreign() => new($"The bridge serves only {host}.");
}
