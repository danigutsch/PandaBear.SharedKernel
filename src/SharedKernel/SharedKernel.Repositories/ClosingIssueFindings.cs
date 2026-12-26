namespace SharedKernel.Repositories;

/// <summary>Words what <see cref="ClosingIssueVerifier"/> found for the references of a pull request.</summary>
internal static class ClosingIssueFindings
{
    /// <summary>The form of a closing reference, for the messages that ask for one.</summary>
    private const string ClosingExample = "Closes #12";

    /// <summary>The advice for a closing verb that stands directly before its reference.</summary>
    public const string WriteWithSpace = $"Write it with a space, such as {ClosingExample}.";

    /// <summary>Returns whether a closing reference to the issue satisfies the check.</summary>
    public static bool Closes(ReferencedIssue? issue) => issue is { IsOpen: true, IsPullRequest: false };

    /// <summary>Returns whether a linking reference to the issue satisfies the check.</summary>
    public static bool Links(ReferencedIssue? issue, string label) => issue is { IsPullRequest: false } && (!issue.IsOpen || issue.HasLabel(label));

    /// <summary>Returns what the forge answered for a reference.</summary>
    public static string Describe(ReferencedIssue? issue) => issue switch
    {
        null => "not readable",
        { IsPullRequest: true } => "pull request",
        { IsOpen: true } => "open issue",
        _ => "closed issue",
    };

    /// <summary>Returns the message for a pull request without a reference that counts.</summary>
    public static string NoReference(string? linkedLabel) => linkedLabel is null
        ? $"Name an open issue with a closing reference such as {ClosingExample}."
        : $"Name an open issue with a closing reference such as {ClosingExample}, or link a closed issue or one with the label {linkedLabel} with Refs #12 or Part of #12.";

    /// <summary>Returns the message for references of which none satisfies the check.</summary>
    /// <param name="closing">The closing references and what the forge answered for each.</param>
    /// <param name="linking">The linking references and what the forge answered for each.</param>
    /// <param name="linkedLabel">The label that makes a linked issue count, or <see langword="null"/>.</param>
    public static string NoneUsable(
        IReadOnlyList<(IssueLink Link, ReferencedIssue? Issue)> closing,
        IReadOnlyList<(IssueLink Link, ReferencedIssue? Issue)> linking,
        string? linkedLabel)
    {
        List<string> sentences = [];
        if (closing.Count > 0)
        {
            sentences.Add($"No closing reference names an open issue: {Reasons(closing, "is closed")}.");
        }

        if (linking.Count > 0)
        {
            sentences.Add($"No linked issue is closed or has the label {linkedLabel}: {Reasons(linking, "is open without the label")}.");
        }

        return string.Join(' ', sentences);
    }

    private static string Reasons(IReadOnlyList<(IssueLink Link, ReferencedIssue? Issue)> references, string issueReason) =>
        string.Join(", ", references.Select(reference => reference.Issue switch
        {
            null => $"{reference.Link} cannot be read",
            { IsPullRequest: true } => $"{reference.Link} is a pull request",
            _ => $"{reference.Link} {issueReason}",
        }));
}
