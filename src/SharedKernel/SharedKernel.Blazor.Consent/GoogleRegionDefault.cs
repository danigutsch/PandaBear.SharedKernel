namespace SharedKernel.Blazor.Consent;

/// <summary>The consent defaults of the Google tag for some regions, which replace the global default of denying everything there.</summary>
public sealed class GoogleRegionDefault
{
    private const GoogleConsentSignals All = GoogleConsentSignals.AdStorage | GoogleConsentSignals.AnalyticsStorage | GoogleConsentSignals.AdUserData | GoogleConsentSignals.AdPersonalization;

    /// <summary>Initializes the region default.</summary>
    /// <param name="regions">ISO 3166-1 alpha-2 country codes or ISO 3166-2 subdivision codes, such as <c>US</c> or <c>US-CA</c>.</param>
    /// <param name="granted">The signals that are granted by default in these regions; the others are denied.</param>
    /// <exception cref="ArgumentException"><paramref name="regions" /> is empty, or has a code that is not an upper-case ISO 3166 code.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="granted" /> has a value that is not a signal.</exception>
    public GoogleRegionDefault(IEnumerable<string> regions, GoogleConsentSignals granted)
    {
        ArgumentNullException.ThrowIfNull(regions);
        var copy = regions.ToArray();
        if (copy.Length == 0 || copy.Any(static region => !TagValue.IsRegion(region)))
        {
            throw new ArgumentException("A region default needs at least one upper-case ISO 3166 region code such as 'US' or 'US-CA'.", nameof(regions));
        }

        if ((granted & ~All) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(granted), "The signals are not defined.");
        }

        Regions = copy;
        Granted = granted;
    }

    /// <summary>Gets the region codes.</summary>
    public IReadOnlyList<string> Regions { get; }

    /// <summary>Gets the signals that are granted by default in these regions.</summary>
    public GoogleConsentSignals Granted { get; }
}
