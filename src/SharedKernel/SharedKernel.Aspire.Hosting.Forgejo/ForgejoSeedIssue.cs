namespace Aspire.Hosting;

/// <summary>An issue that a seeded repository starts with.</summary>
/// <param name="Title">The title.</param>
/// <param name="Body">The body, in Markdown.</param>
public sealed record ForgejoSeedIssue(string Title, string Body)
{
    /// <summary>Gets the names of its labels. A label is created when the repository lacks it.</summary>
    public IReadOnlyList<string> Labels { get; init; } = [];

    /// <summary>Gets the account that opens the issue, or <see langword="null"/> for the administrator. The account is created when it is missing.</summary>
    public string? Author { get; init; }
}
