namespace SharedKernel.Blazor.Consent;

/// <summary>The four Consent Mode v2 signals of the Google tag.</summary>
[Flags]
public enum GoogleConsentSignals
{
    /// <summary>No signal.</summary>
    None = 0,

    /// <summary><c>ad_storage</c>: whether advertising cookies may be stored.</summary>
    AdStorage = 1,

    /// <summary><c>analytics_storage</c>: whether analytics cookies may be stored.</summary>
    AnalyticsStorage = 2,

    /// <summary><c>ad_user_data</c>: whether user data may be sent to Google for advertising.</summary>
    AdUserData = 4,

    /// <summary><c>ad_personalization</c>: whether personalised advertising may be used.</summary>
    AdPersonalization = 8,
}
