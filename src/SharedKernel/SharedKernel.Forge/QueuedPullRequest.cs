namespace SharedKernel.Forge;

/// <summary>An open pull request as one round of the train judges it.</summary>
/// <param name="Number">The number that the forge shows.</param>
/// <param name="Head">The reference with the changes.</param>
/// <param name="Sha">The commit that the head is at.</param>
/// <param name="Base">The branch that the changes are for.</param>
/// <param name="Title">The title.</param>
/// <param name="Body">The description.</param>
/// <param name="Status">What the checks of <paramref name="Sha"/> say.</param>
/// <param name="Behind">The commits of the base that the head does not contain.</param>
/// <param name="Mergeable">Whether the forge can merge it without a conflict.</param>
internal sealed record QueuedPullRequest(long Number, string Head, string Sha, string Base, string Title, string Body, CheckState Status, int Behind, bool Mergeable)
{
    /// <summary>Gets whether the train already has a verdict about this head. Such a row is listed only so that a pull request stacked on it is held.</summary>
    public bool Parked { get; init; }

    /// <summary>
    /// Gets why the train and the stack commands leave this pull request alone, or <see langword="null"/> when they handle it.
    /// A refused pull request is never merged, rebased, batched or closed, its branch name is never used, and it is the base of no stack.
    /// </summary>
    public string? Refused { get; init; }

    /// <summary>Gets the topic that the forge identifies a pull request without a branch by; otherwise <see langword="null"/>.</summary>
    public string? Topic { get; init; }
}
