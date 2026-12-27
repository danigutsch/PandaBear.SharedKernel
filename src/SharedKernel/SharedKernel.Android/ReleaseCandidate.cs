namespace SharedKernel.Android;

/// <summary>A release that passes the declared filters.</summary>
/// <param name="Position">Its position among the releases that are not drafts, from 1.</param>
/// <param name="Tag">The tag.</param>
/// <param name="Title">The title.</param>
/// <param name="Assets">The matching APK files.</param>
internal sealed record ReleaseCandidate(int Position, string Tag, string Title, string[] Assets);
