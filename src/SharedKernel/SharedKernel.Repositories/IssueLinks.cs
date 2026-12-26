namespace SharedKernel.Repositories;

/// <summary>The issues that the text of a pull request names, each once and in the order of the text.</summary>
/// <param name="Closing">The issues after a closing verb, such as <c>Closes</c>.</param>
/// <param name="Linking">The issues after a linking form, such as <c>Refs</c>.</param>
internal sealed record IssueLinks(IReadOnlyList<IssueLink> Closing, IReadOnlyList<IssueLink> Linking);
