using System.Globalization;

namespace SharedKernel.Repositories;

/// <summary>Verifies that a pull request names an open issue that merging it closes.</summary>
public static class ClosingIssueVerifier
{
    private const int CommitIdLength = 40;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Reads the pull request from <paramref name="source"/>, requires it to be open with the head commit of
    /// <paramref name="request"/>, and finds the closing references in its title, description and branch name: <c>close</c>,
    /// <c>closes</c>, <c>closed</c>, <c>fix</c>, <c>fixes</c>, <c>fixed</c>, <c>resolve</c>, <c>resolves</c> or
    /// <c>resolved</c>, an optional colon, white space, and <c>#number</c> or <c>owner/name#number</c>. Fenced code blocks,
    /// block quotes, HTML comments and code spans of the description do not count. One referenced issue that is open and
    /// not a pull request satisfies the check. A closing verb directly before its reference, <c>closes</c> and
    /// <c>#number</c> without white space, closes nothing on the forge and ends the check, also with
    /// <see cref="ClosingIssueRequest.AllowNoReference"/>.
    /// </summary>
    /// <remarks>
    /// With <see cref="ClosingIssueRequest.LinkedLabel"/>, and when no closing reference is usable, a linking reference
    /// (<c>Ref</c>, <c>Refs</c> or <c>Part of</c> in place of the closing verb) also satisfies the check when its issue is
    /// closed or has that label. The text may hold at most 256 KiB and 32 distinct references, and the check ends after
    /// 60 seconds. A line for each reference that was read goes to <paramref name="output"/>.
    /// </remarks>
    /// <param name="source">The pull requests and issues of the forge.</param>
    /// <param name="request">The pull request to check.</param>
    /// <param name="output">Receives what each reference names, and the result of a passed check.</param>
    /// <param name="error">Receives why the check did not pass.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>
    /// 0 when a reference satisfies the check; 1 when there are references and none does; 2 when there is no reference, a
    /// closing verb has no white space before its reference, the request is invalid, the pull request is closed or has another head commit, or the forge cannot be read.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> Run(
        IPullRequestIssueSource source, ClosingIssueRequest request, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        await Run(source, request, output, error, TimeProvider.System, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs the check with an explicit time source for its deadline.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static async Task<int> Run(
        IPullRequestIssueSource source, ClosingIssueRequest request, TextWriter output, TextWriter error, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(timeProvider);

        if (InvalidRequest(request, out var number) is { } invalid)
        {
            return await Stop(error, invalid, cancellationToken).ConfigureAwait(false);
        }

        using var deadline = new CancellationTokenSource(Deadline, timeProvider);
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            return await Check(source, number, request, output, error, limited.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return await Stop(error, string.Create(CultureInfo.InvariantCulture, $"The check did not finish within {Deadline.TotalSeconds} seconds."), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or InvalidDataException)
        {
            // WHY: the source and the reference reader word these messages themselves; neither repeats the forge or the pull request.
            return await Stop(error, exception.Message, cancellationToken).ConfigureAwait(false);
        }
    }

    private static string? InvalidRequest(ClosingIssueRequest request, out long number)
    {
        if (!long.TryParse(request.PullRequest, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1)
        {
            return "The pull request number must be a positive whole number.";
        }

        if (request.Head is not { Length: CommitIdLength } || !request.Head.All(char.IsAsciiHexDigit))
        {
            return "The head must be the full commit ID of the pull request head: 40 hexadecimal digits.";
        }

        return request.LinkedLabel is not null && string.IsNullOrWhiteSpace(request.LinkedLabel) ? "The linked label must not be blank." : null;
    }

    private static async Task<int> Check(
        IPullRequestIssueSource source, long number, ClosingIssueRequest request, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var pullRequest = await source.ReadPullRequest(number, ct).ConfigureAwait(false);
        if (pullRequest.Number != number || !pullRequest.IsOpen || !string.Equals(pullRequest.HeadCommit, request.Head, StringComparison.OrdinalIgnoreCase))
        {
            return await Stop(error, string.Create(CultureInfo.InvariantCulture, $"Pull request {number} is closed or its head commit is not the given one."), ct).ConfigureAwait(false);
        }

        if (string.IsNullOrWhiteSpace(pullRequest.Title) || string.IsNullOrWhiteSpace(pullRequest.HeadBranch))
        {
            return await Stop(error, string.Create(CultureInfo.InvariantCulture, $"Pull request {number} has no title or no branch name."), ct).ConfigureAwait(false);
        }

        var links = IssueLinkReferences.Read(source.Repository, pullRequest.Title, pullRequest.Body, pullRequest.HeadBranch, withLinks: request.LinkedLabel is not null);
        if (links.Closing.Count == 0 && links.Linking.Count == 0)
        {
            if (request.AllowNoReference)
            {
                await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Pull request {number} names no issue.").AsMemory(), ct).ConfigureAwait(false);
                return 0;
            }

            return await Stop(error, ClosingIssueFindings.NoReference(request.LinkedLabel), ct).ConfigureAwait(false);
        }

        var closing = await ReadAll(source, links.Closing, output, ct).ConfigureAwait(false);
        if (Satisfying(closing, ClosingIssueFindings.Closes) is { Length: > 0 } closed)
        {
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Pull request {number} closes {closed}.").AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        // WHY: links are read only now, so that a link can never stand in for a closing reference that is usable.
        var linking = await ReadAll(source, links.Linking, output, ct).ConfigureAwait(false);
        if (Satisfying(linking, issue => ClosingIssueFindings.Links(issue, request.LinkedLabel!)) is { Length: > 0 } linked)
        {
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Pull request {number} links {linked} without closing an issue.").AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        await error.WriteLineAsync(ClosingIssueFindings.NoneUsable(closing, linking, request.LinkedLabel).AsMemory(), ct).ConfigureAwait(false);
        return 1;
    }

    private static async Task<List<(IssueLink Link, ReferencedIssue? Issue)>> ReadAll(
        IPullRequestIssueSource source, IReadOnlyList<IssueLink> links, TextWriter output, CancellationToken ct)
    {
        List<(IssueLink Link, ReferencedIssue? Issue)> read = [];
        foreach (var link in links)
        {
            var issue = await source.ReadIssue(link.Repository, link.Number, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"{link}: {ClosingIssueFindings.Describe(issue)}".AsMemory(), ct).ConfigureAwait(false);
            read.Add((link, issue));
        }

        return read;
    }

    private static string Satisfying(List<(IssueLink Link, ReferencedIssue? Issue)> references, Func<ReferencedIssue?, bool> satisfies) =>
        string.Join(", ", references.Where(reference => satisfies(reference.Issue)).Select(static reference => reference.Link.ToString()));

    private static async Task<int> Stop(TextWriter error, string message, CancellationToken ct)
    {
        await error.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
        return 2;
    }
}
