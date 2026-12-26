namespace SharedKernel.Repositories;

/// <summary>Where a branch is published.</summary>
/// <param name="Remote">The name of the remote.</param>
/// <param name="Target">The complete name of the branch on the remote.</param>
/// <param name="Tracking">The complete name of the local reference that follows it.</param>
/// <param name="FetchedTip">The commit of <paramref name="Tracking"/>, which the person could review.</param>
internal sealed record SigningUpstream(string Remote, string Target, string Tracking, string FetchedTip)
{
    /// <summary>Reads the upstream of a branch.</summary>
    /// <exception cref="InvalidOperationException">The branch has no remote-tracking upstream, or one of its names is not valid.</exception>
    public static async Task<SigningUpstream> Read(SigningGit git, string branch, CancellationToken cancellationToken)
    {
        var fields = await git.Read(
            ["for-each-ref", "--format=%(upstream:remotename)%00%(upstream:remoteref)%00%(upstream)", "--", branch], cancellationToken).ConfigureAwait(false);
        if (fields.Split('\0') is not [var remote, var target, var tracking]
            || remote is "" or "."
            || remote.StartsWith('-', StringComparison.Ordinal)
            || !target.StartsWith("refs/heads/", StringComparison.Ordinal)
            || !tracking.StartsWith("refs/remotes/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The branch needs one remote-tracking upstream.");
        }

        foreach (var name in (string[])["refs/remotes/" + remote + "/name", target, tracking])
        {
            await git.RequireReferenceName(name, cancellationToken).ConfigureAwait(false);
        }

        return new SigningUpstream(remote, target, tracking, await git.ReadCommit(tracking, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Refuses a main branch and a base that is the branch itself.</summary>
    /// <param name="branch">The complete name of the local branch.</param>
    /// <param name="baseReference">The complete name of the base, or an empty text when the base is a commit id.</param>
    /// <exception cref="InvalidOperationException">The branch must not be replaced.</exception>
    public void RequireReplaceable(string branch, string baseReference)
    {
        const string heads = "refs/heads/";
        string[] own = [branch, Target, Tracking, "refs/remotes/" + Remote + "/" + branch[heads.Length..]];
        if (own.Contains(baseReference, StringComparer.Ordinal)
            || new[] { branch, Target }.Any(static name => name is heads + "main" or heads + "master"))
        {
            throw new InvalidOperationException("The main or base branch cannot be replaced.");
        }
    }
}
