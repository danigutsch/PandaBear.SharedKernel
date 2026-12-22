namespace SharedKernel.Repositories;

/// <summary>Opens draft pull requests, and closes one that the forge did not make a draft.</summary>
/// <param name="operation">What the requests are for; it starts every message.</param>
/// <param name="repository">The repository, as <c>owner/name</c>.</param>
/// <param name="send">Sends a request.</param>
internal sealed class ForgeDrafts(string operation, string repository, Func<ForgeRequest, CancellationToken, Task<ForgeAnswer>> send)
{
    private readonly ForgeItems _items = new(operation);

    /// <summary>Opens a pull request, and fails unless it is a draft.</summary>
    /// <param name="create">The request that opens it.</param>
    /// <param name="close">Creates the request, without a body, that changes the pull request with a number.</param>
    /// <param name="cancellationToken">The token that cancels opening it.</param>
    /// <exception cref="InvalidOperationException">The forge refuses the request or returns an invalid answer, or the pull request is not a draft.</exception>
    public async Task<RepositoryPullRequest> Open(ForgeRequest create, Func<long, ForgeRequest> close, CancellationToken cancellationToken)
    {
        var answer = await send(create, cancellationToken).ConfigureAwait(false);

        // WHY: the number and the draft state are read first, so that a pull request that is ready to merge is closed even when the rest is invalid.
        var (number, isDraft) = _items.DraftState(answer.Content);
        if (isDraft)
        {
            return _items.PullRequest(answer.Content);
        }

        try
        {
            // WHY: a caller that stops now must not leave it open. The time limit of the request still applies.
            await send(close(number) with { Body = ForgeItems.Json(static writer => writer.WriteString("state", "closed")) }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new InvalidOperationException($"{operation}: pull request {number} of {repository} is not a draft and is probably still open, because closing it failed. Close it by hand. {exception.Message}", exception);
        }

        throw new InvalidOperationException($"{operation}: pull request {number} of {repository} was closed, because the forge did not make it a draft.");
    }
}
