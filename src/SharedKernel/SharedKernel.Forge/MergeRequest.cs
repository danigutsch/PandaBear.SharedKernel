namespace SharedKernel.Forge;

/// <summary>A request to land a pull request.</summary>
/// <param name="HeadSha">The commit that was judged. The forge refuses when the head has moved from it.</param>
/// <param name="Style">How to land it.</param>
/// <param name="DeleteBranch">Whether the forge deletes the head branch, which moves the pull requests that target it to the base.</param>
public sealed record MergeRequest(string HeadSha, MergeStyle Style, bool DeleteBranch);
