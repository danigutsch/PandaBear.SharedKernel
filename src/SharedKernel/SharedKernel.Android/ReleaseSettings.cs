namespace SharedKernel.Android;

/// <summary>How far <see cref="ReleaseCheck"/> looks back.</summary>
/// <param name="Window">The number of releases, without drafts, that a check of the published releases reads for an app without a window of its own.</param>
/// <param name="CaptureWindow">The number of releases that the recorded list of a pin was made for. It also bounds which releases can match a rejected tag.</param>
public sealed record ReleaseSettings(int Window = 20, int CaptureWindow = 20)
{
    /// <summary>The most releases that one request to GitHub returns.</summary>
    public const int MaxWindow = 100;

    /// <summary>Gets the first problem, which starts with a property name, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        { Window: < 1 or > MaxWindow } => "window must be from 1 to 100.",
        { CaptureWindow: < 1 or > MaxWindow } => "captureWindow must be from 1 to 100.",
        _ => null,
    };
}
