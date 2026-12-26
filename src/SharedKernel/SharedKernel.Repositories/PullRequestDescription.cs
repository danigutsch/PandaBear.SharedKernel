namespace SharedKernel.Repositories;

/// <summary>What a pull request says about itself, as its forge has it now. Its author writes the text, so it is untrusted.</summary>
/// <param name="Number">The number that the forge shows.</param>
/// <param name="IsOpen">Whether it is open.</param>
/// <param name="HeadCommit">The full ID of the newest commit of its branch.</param>
/// <param name="HeadBranch">The branch with the changes.</param>
/// <param name="Title">The title.</param>
/// <param name="Body">The description in Markdown, or an empty string.</param>
public sealed record PullRequestDescription(long Number, bool IsOpen, string HeadCommit, string HeadBranch, string Title, string Body);
