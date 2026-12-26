namespace SharedKernel.Forge;

/// <summary>An open pull request, as the forge lists it.</summary>
/// <param name="Number">The number that the forge shows.</param>
/// <param name="Title">The title.</param>
/// <param name="Body">The description; empty when there is none.</param>
/// <param name="Head">The reference with the changes: a branch name, or <c>refs/pull/N/head</c> for a pull request that was pushed without a branch.</param>
/// <param name="HeadSha">The commit that <paramref name="Head"/> is at.</param>
/// <param name="Base">The branch that the changes are for.</param>
/// <param name="Mergeable">Whether the forge can merge it without a conflict.</param>
/// <param name="FromFork">
/// Whether <paramref name="Head"/> is in another repository than <paramref name="Base"/>. Such a head only shares its name
/// with a branch of this repository, and whoever opened the pull request needs no write access to this repository.
/// </param>
/// <param name="Draft">Whether its author marked it as not ready to land.</param>
/// <param name="Topic">
/// For a pull request that was pushed without a branch, the topic that the forge identifies it by, which a later push must
/// name to update it; <see langword="null"/> when the forge does not tell it, and for a pull request with a branch.
/// </param>
public sealed record OpenPullRequest(long Number, string Title, string Body, string Head, string HeadSha, string Base, bool Mergeable, bool FromFork, bool Draft, string? Topic);
