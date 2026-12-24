namespace SharedKernel.GitHubApp;

/// <summary>Reads the permissions that narrow an installation token.</summary>
public static class TokenPermissions
{
    private static readonly string[] Levels = ["read", "write", "admin"];

    /// <summary>Parses a list such as <c>contents=write,pull_requests=write,metadata=read</c>.</summary>
    /// <param name="text">Comma-separated <c>name=level</c> pairs. A name is lowercase letters and underscores; a level is <c>read</c>, <c>write</c>, or <c>admin</c>.</param>
    /// <returns>The permissions by name, in the order given.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">The list is empty, a pair is malformed, or a name repeats.</exception>
    public static IReadOnlyDictionary<string, string> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var permissions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in text.Split(',', StringSplitOptions.TrimEntries))
        {
            var parts = pair.Split('=');
            if (parts is not [var name, var level] || !IsName(name) || !Levels.Contains(level, StringComparer.Ordinal) || !permissions.TryAdd(name, level))
            {
                throw new GitHubAppException("Permissions must be a list of unique name=level pairs, such as contents=write,metadata=read, with level read, write, or admin.") { Failure = GitHubAppFailure.InvalidInput };
            }
        }

        return permissions;
    }

    private static bool IsName(string name) => name.Length > 0 && name.All(static character => char.IsAsciiLetterLower(character) || character == '_');
}
