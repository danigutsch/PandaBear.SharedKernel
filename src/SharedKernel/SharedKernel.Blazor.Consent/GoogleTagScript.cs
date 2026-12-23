using System.Globalization;
using System.Text;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>Builds the inline script of the Google tag from validated settings only.</summary>
internal static class GoogleTagScript
{
    /// <summary>The address of the script, up to the id.</summary>
    public const string LoaderAddress = "https://www.googletagmanager.com/gtag/js?id=";

    private static readonly (GoogleConsentSignals Signal, string Name)[] Signals =
    [
        (GoogleConsentSignals.AdStorage, "ad_storage"),
        (GoogleConsentSignals.AnalyticsStorage, "analytics_storage"),
        (GoogleConsentSignals.AdUserData, "ad_user_data"),
        (GoogleConsentSignals.AdPersonalization, "ad_personalization"),
    ];

    /// <summary>Maps the granted categories to the signals to grant.</summary>
    /// <param name="isGranted">Tells whether a category is granted.</param>
    /// <param name="advertisingSignals">Whether Marketing grants the ads signals.</param>
    /// <returns>The signals.</returns>
    public static GoogleConsentSignals GrantedBy(Func<ConsentCategory, bool> isGranted, bool advertisingSignals)
    {
        var granted = GoogleConsentSignals.None;
        if (isGranted(ConsentCategory.Analytics))
        {
            granted |= GoogleConsentSignals.AnalyticsStorage;
        }

        if (advertisingSignals && isGranted(ConsentCategory.Marketing))
        {
            granted |= GoogleConsentSignals.AdStorage | GoogleConsentSignals.AdUserData | GoogleConsentSignals.AdPersonalization;
        }

        return granted;
    }

    /// <summary>Builds the inline script.</summary>
    /// <param name="options">The validated settings.</param>
    /// <param name="granted">The signals to grant after the default.</param>
    /// <returns>The script text.</returns>
    public static string Build(GoogleTagOptions options, GoogleConsentSignals granted)
    {
        var script = new StringBuilder("window.dataLayer=window.dataLayer||[];function gtag(){dataLayer.push(arguments);}");
        var wait = ((long)options.WaitForUpdate.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);
        script.Append("gtag('consent','default',{").Append(Pairs(GoogleConsentSignals.None)).Append(",'wait_for_update':").Append(wait).Append("});");
        foreach (var region in options.RegionDefaults)
        {
            script.Append("gtag('consent','default',{").Append(Pairs(region.Granted)).Append(",'region':[")
                .AppendJoin(',', region.Regions.Select(static code => "'" + code + "'")).Append("],'wait_for_update':").Append(wait).Append("});");
        }

        if (granted != GoogleConsentSignals.None)
        {
            script.Append("gtag('consent','update',{").Append(Pairs(granted)).Append("});");
            script.Append("gtag('js',new Date());gtag('config','").Append(options.MeasurementId).Append("');");
        }

        return script.ToString();
    }

    private static string Pairs(GoogleConsentSignals granted) =>
        string.Join(',', Signals.Select(pair => "'" + pair.Name + "':'" + (granted.HasFlag(pair.Signal) ? "granted" : "denied") + "'"));
}
