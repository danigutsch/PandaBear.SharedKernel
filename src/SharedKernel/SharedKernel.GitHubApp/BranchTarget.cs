namespace SharedKernel.GitHubApp;

/// <summary>A branch of a GitHub repository, validated so that it can be part of an API path.</summary>
public sealed record BranchTarget
{
    private BranchTarget(string repository, string branch)
    {
        Repository = repository;
        Branch = branch;
    }

    /// <summary>Gets the repository as <c>owner/name</c>.</summary>
    public string Repository { get; }

    /// <summary>Gets the branch name without <c>refs/heads/</c>.</summary>
    public string Branch { get; }

    /// <summary>Validates a repository and a branch.</summary>
    /// <param name="repository">The repository as <c>owner/name</c>: ASCII letters, digits, <c>-</c>, <c>.</c>, and <c>_</c> in each part.</param>
    /// <param name="branch">The branch: ASCII letters, digits, <c>-</c>, <c>.</c>, <c>_</c>, and <c>/</c>, without <c>..</c>, <c>//</c>, <c>/.</c>, <c>.lock</c> endings, or a leading or trailing <c>-</c>, <c>.</c>, or <c>/</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">A name is outside those rules.</exception>
    public static BranchTarget Create(string repository, string branch)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(branch);
        return IsRepository(repository) && IsBranch(branch)
            ? new BranchTarget(repository, branch)
            : throw new GitHubAppException("The repository must be owner/name and the branch a plain branch name of letters, digits, '-', '.', '_', and '/'.") { Failure = GitHubAppFailure.InvalidInput };
    }

    private static bool IsRepository(string value) =>
        value.Split('/') is [var owner, var name] && IsPart(owner) && IsPart(name);

    private static bool IsPart(string part) =>
        part.Length > 0 && part is not ("." or "..") && part.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_');

    /// <summary>Returns whether <paramref name="value"/> is a branch name within the rules of <see cref="Create"/>.</summary>
    internal static bool IsBranch(string value) =>
        value.Length > 0
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_' or '/')
        && value[0] is not ('-' or '.' or '/')
        && value[^1] is not ('.' or '/')
        && !value.Contains("..", StringComparison.Ordinal)
        && !value.Contains("//", StringComparison.Ordinal)
        && !value.Contains("/.", StringComparison.Ordinal)
        && !value.EndsWith(".lock", StringComparison.Ordinal);
}
