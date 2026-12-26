namespace SharedKernel.Android;

/// <summary>What a selection found in a release list.</summary>
/// <param name="Tags">The tags of the releases that Obtainium could install.</param>
/// <param name="SkippedCount">The number of newer releases without a matching APK.</param>
/// <param name="Problem">Why the releases do not match the pin, or <see langword="null"/>.</param>
internal sealed record ReleaseFinding(IReadOnlyList<string> Tags, int SkippedCount, string? Problem);
