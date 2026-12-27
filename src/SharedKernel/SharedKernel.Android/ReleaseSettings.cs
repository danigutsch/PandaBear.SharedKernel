using System.Text.Json.Serialization;

namespace SharedKernel.Android;

/// <summary>How far <see cref="ReleaseCheck"/> looks back. <see cref="PhoneConfiguration"/> creates only valid settings.</summary>
public sealed record ReleaseSettings
{
    private const int DefaultWindow = 20;

    /// <summary>Creates settings that <see cref="Problem"/> judges.</summary>
    [JsonConstructor]
    internal ReleaseSettings(int window = DefaultWindow, int captureWindow = DefaultWindow)
    {
        Window = window;
        CaptureWindow = captureWindow;
    }

    /// <summary>Gets the number of releases, without drafts, that a check of the published releases reads for an app without a window of its own.</summary>
    public int Window { get; }

    /// <summary>Gets the number of releases that the recorded list of a pin was made for. It also bounds which releases can match a rejected tag.</summary>
    public int CaptureWindow { get; }

    /// <summary>The most releases that one request to GitHub returns.</summary>
    internal const int MaxWindow = 100;

    /// <summary>Gets the first problem, which starts with a property name, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        { Window: < 1 or > MaxWindow } => "window must be from 1 to 100.",
        { CaptureWindow: < 1 or > MaxWindow } => "captureWindow must be from 1 to 100.",
        _ => null,
    };

    /// <summary>Returns these settings with another number of published releases.</summary>
    /// <param name="window">The number of releases, from 1 to 100.</param>
    /// <exception cref="InvalidOperationException">The number is out of range.</exception>
    public ReleaseSettings WithWindow(int window)
    {
        ReleaseSettings changed = new(window, CaptureWindow);
        return changed.Problem is { } problem ? throw new InvalidOperationException("The release settings are invalid: " + problem) : changed;
    }
}
