namespace SharedKernel.GitHubApp;

/// <summary>What GitHub reports about a commit that the App published.</summary>
/// <param name="Oid">The commit id.</param>
/// <param name="SignatureState">The signature state, such as <c>VALID</c>, or <c>NONE</c> when the commit has no signature.</param>
/// <param name="IsValid">Whether GitHub considers the signature valid.</param>
/// <param name="SignedByGitHub">Whether GitHub made the signature.</param>
/// <param name="Signer">The login of the signer, or <see langword="null"/>.</param>
/// <param name="AuthorLogin">The login of the author, or <see langword="null"/>.</param>
/// <param name="CommitterName">The name of the committer.</param>
/// <param name="CommitterEmail">The email of the committer.</param>
/// <param name="CoAuthorListed">Whether the author list holds the identity of the <c>Co-authored-by</c> trailer; informational.</param>
public sealed record CommitFacts(string Oid, string SignatureState, bool IsValid, bool SignedByGitHub, string? Signer, string? AuthorLogin, string CommitterName, string CommitterEmail, bool CoAuthorListed)
{
    /// <summary>The name of the committer of a commit made through the API.</summary>
    internal const string CommitterIdentityName = "GitHub";
    /// <summary>The email of the committer of a commit made through the API.</summary>
    internal const string CommitterIdentityEmail = "noreply@github.com";

    /// <summary>
    /// Returns what differs from a commit that GitHub signed on behalf of an App: a valid signature made by GitHub, an
    /// author that is a bot account, and GitHub as the committer. Empty when nothing differs.
    /// </summary>
    public IReadOnlyList<string> Differences()
    {
        var differences = new List<string>();
        if (SignatureState != "VALID" || !IsValid || !SignedByGitHub)
        {
            differences.Add($"signature: state={SignatureState} isValid={IsValid} wasSignedByGitHub={SignedByGitHub}, expected VALID, true, true");
        }

        if (AuthorLogin is null || !AuthorLogin.EndsWith("[bot]", StringComparison.Ordinal))
        {
            differences.Add($"author: login={AuthorLogin ?? "none"}, expected the App's bot account");
        }

        if (CommitterName != CommitterIdentityName || CommitterEmail != CommitterIdentityEmail)
        {
            differences.Add($"committer: {CommitterName} <{CommitterEmail}>, expected {CommitterIdentityName} <{CommitterIdentityEmail}>");
        }

        return differences;
    }
}
