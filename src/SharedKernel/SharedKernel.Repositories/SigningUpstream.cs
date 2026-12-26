using System.Text.RegularExpressions;

namespace SharedKernel.Repositories;

/// <summary>Where a branch is published.</summary>
/// <param name="Remote">The name of the remote.</param>
/// <param name="Target">The complete name of the branch on the remote.</param>
/// <param name="Tracking">The complete name of the local reference that follows it.</param>
/// <param name="FetchedTip">The commit of <paramref name="Tracking"/>, which the person could review, or <see langword="null"/> when no commit was fetched.</param>
internal sealed partial record SigningUpstream(string Remote, string Target, string Tracking, string? FetchedTip)
{
    private const string Heads = "refs/heads/";

    /// <summary>Reads the upstream of a branch. The remote can lack the upstream branch, because the push can create it.</summary>
    /// <exception cref="InvalidOperationException">No remote-tracking upstream is configured, or one of its names is not valid or too long to review.</exception>
    public static async Task<SigningUpstream> Read(SigningGit git, string branch, CancellationToken cancellationToken)
    {
        var fields = await git.Read(
            ["for-each-ref", "--format=%(upstream:remotename)%00%(upstream:remoteref)%00%(upstream)", "--", branch], cancellationToken).ConfigureAwait(false);
        if (fields.Split('\0') is not [var remote, var target, var tracking]
            || remote is "" or "."
            || remote.StartsWith('-', StringComparison.Ordinal)
            || !target.StartsWith(Heads, StringComparison.Ordinal)
            || !tracking.StartsWith("refs/remotes/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(DescribeMissing(branch[Heads.Length..]));
        }

        foreach (var name in (string[])["refs/remotes/" + remote + "/name", target, tracking])
        {
            await git.RequireReferenceName(name, cancellationToken).ConfigureAwait(false);
        }

        foreach (var (name, value) in ((string, string)[])[("push remote", remote), ("push target", target), ("tracking reference", tracking)])
        {
            SigningPreview.RequireReviewable(name, value);
        }

        var hasFetched = await git.FindReference(tracking, cancellationToken).ConfigureAwait(false) is not null;
        return new SigningUpstream(remote, target, tracking, hasFetched ? await git.ReadCommit(tracking, cancellationToken).ConfigureAwait(false) : null);
    }

    /// <summary>Refuses a main branch and a base that is the branch itself.</summary>
    /// <param name="branch">The complete name of the local branch.</param>
    /// <param name="baseReference">The complete name of the base, or an empty text when the base is a commit id.</param>
    /// <exception cref="InvalidOperationException">The branch must not be replaced.</exception>
    public void RequireReplaceable(string branch, string baseReference)
    {
        string[] own = [branch, Target, Tracking, "refs/remotes/" + Remote + "/" + branch[Heads.Length..]];
        if (own.Contains(baseReference, StringComparer.Ordinal)
            || new[] { branch, Target }.Any(static name => name is Heads + "main" or Heads + "master"))
        {
            throw new InvalidOperationException("The main or base branch cannot be replaced.");
        }
    }

    /// <summary>Refuses to create a branch that was there when it was fetched, or one of another name than the local branch.</summary>
    /// <param name="branch">The complete name of the local branch.</param>
    /// <exception cref="InvalidOperationException">The remote must not get the branch.</exception>
    public void RequireCreatable(string branch)
    {
        if (FetchedTip is not null)
        {
            throw new InvalidOperationException(
                "The selected remote branch no longer exists. To create it again, remove its tracking reference first, for example with git fetch --prune.");
        }

        if (Target != branch)
        {
            throw new InvalidOperationException(
                $"The push would create {Target} on the remote, but the local branch is {branch}. Only a branch of the same name is created. Correct the upstream, or rename the local branch.");
        }
    }

    /// <summary>
    /// Names the commands that configure an upstream. The name of the branch is part of them only when no shell gives one of
    /// its characters a meaning, because the person copies them.
    /// </summary>
    private static string DescribeMissing(string name)
    {
        var commands = PlainName().IsMatch(name)
            ? $"git config branch.{name}.remote <remote>\ngit config branch.{name}.merge {Heads}{name}"
            : $"git config 'branch.<name>.remote' <remote>\ngit config 'branch.<name>.merge' '{Heads}<name>'";
        return "The branch needs one remote-tracking upstream, which says where it is pushed. The branch does not have to exist on the remote. "
            + "Set an upstream, whose remote must fetch its branches, with:\n" + commands;
    }

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_./-]*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainName();
}
