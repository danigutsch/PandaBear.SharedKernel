namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>An immutable full-state Branding settings revision.</summary>
internal sealed class BrandingSettingsRevisionRecord
{
    /// <summary>The unique rule of the source epoch and revision: one revision per number in a lineage.</summary>
    public const string UniqueRule = "branding.settings-revision";

    // Entity Framework materializes the row through its properties.
    private BrandingSettingsRevisionRecord()
    {
    }

    /// <summary>Unique identifier of the revision.</summary>
    public Guid Id
    {
        get; private init;
    }

    /// <summary>Source epoch the revision belongs to.</summary>
    public Guid SourceEpoch
    {
        get; private init;
    }

    /// <summary>Monotonic revision number within the source epoch.</summary>
    public long SourceRevision
    {
        get; private init;
    }

    /// <summary>Display name of the brand at this revision.</summary>
    public string BrandName { get; private init; } = string.Empty;

    /// <summary>Primary brand color as a CSS color.</summary>
    public string PrimaryColor { get; private init; } = string.Empty;

    /// <summary>Accent brand color as a CSS color.</summary>
    public string AccentColor { get; private init; } = string.Empty;

    /// <summary>Background color as a CSS color.</summary>
    public string BackgroundColor { get; private init; } = string.Empty;

    /// <summary>Text color as a CSS color.</summary>
    public string TextColor { get; private init; } = string.Empty;

    /// <summary>Font family used for headings.</summary>
    public string HeadingFontFamily { get; private init; } = string.Empty;

    /// <summary>Font family used for body text.</summary>
    public string BodyFontFamily { get; private init; } = string.Empty;

    /// <summary>Logo URI, or null when no logo was set.</summary>
    public string? LogoUri
    {
        get; private init;
    }

    /// <summary>Content address of the logo at this revision, or null when no logo was set.</summary>
    public string? LogoSha256
    {
        get; private init;
    }

    /// <summary>When the revision was committed.</summary>
    public DateTimeOffset CommittedAt
    {
        get; private init;
    }

    /// <summary>Captures the current settings record as an immutable revision committed at the given time.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static BrandingSettingsRevisionRecord Capture(BrandingSettingsRecord current, DateTimeOffset committedAt)
    {
        ArgumentNullException.ThrowIfNull(current);

        return new BrandingSettingsRevisionRecord
        {
            Id = Guid.CreateVersion7(),
            SourceEpoch = current.SourceEpoch,
            SourceRevision = current.SourceRevision,
            BrandName = current.BrandName,
            PrimaryColor = current.PrimaryColor,
            AccentColor = current.AccentColor,
            BackgroundColor = current.BackgroundColor,
            TextColor = current.TextColor,
            HeadingFontFamily = current.HeadingFontFamily,
            BodyFontFamily = current.BodyFontFamily,
            LogoUri = current.LogoUri,
            LogoSha256 = current.LogoSha256,
            CommittedAt = committedAt
        };
    }
}
