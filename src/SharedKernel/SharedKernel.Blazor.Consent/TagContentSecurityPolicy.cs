namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The Content Security Policy sources that the active tags need, by directive, so an application that turns a tag on by configuration
/// does not edit its policy by hand. Resolve it from the services after <c>AddGoogleTag</c> or <c>AddMetaPixel</c>. Every list is empty
/// when no tag is active. The sources do not depend on the visitor's consent: the policy is the same for every request, and the tags
/// decide per request what to load.
/// </summary>
/// <remarks>
/// The Google sources are those of Google's Content Security Policy guide for Google Analytics: the list "without any Ads features",
/// or the full list when <see cref="GoogleTagOptions.AdvertisingSignals" /> is on. The full list of the guide also has
/// <c>https://*.google.&lt;TLD&gt;</c> for Google's country domains, which one source cannot express and which is left out. The Meta script source is the host that Meta's documentation names;
/// <c>https://www.facebook.com</c> is where the pixel sends its events.
/// </remarks>
public sealed class TagContentSecurityPolicy
{
    private const string GoogleTagManager = "https://www.googletagmanager.com";
    private const string GoogleAnalytics = "https://*.google-analytics.com";
    private const string Google = "https://*.google.com";
    private const string DoubleClick = "https://*.g.doubleclick.net";
    private const string GoogleSyndication = "https://pagead2.googlesyndication.com";
    private const string MetaScripts = "https://connect.facebook.net";
    private const string MetaEvents = "https://www.facebook.com";

    /// <summary>Initializes the sources from the settings of the tags.</summary>
    /// <param name="google">The settings of the Google tag.</param>
    /// <param name="meta">The settings of the Meta Pixel.</param>
    internal TagContentSecurityPolicy(GoogleTagOptions google, MetaPixelOptions meta)
    {
        List<string> script = [], image = [], connect = [], frame = [];
        if (google.IsActive)
        {
            script.Add(GoogleTagManager);
            image.AddRange([GoogleTagManager, GoogleAnalytics]);
            connect.AddRange([GoogleTagManager, GoogleAnalytics, Google]);
            if (google.AdvertisingSignals)
            {
                image.AddRange([Google, DoubleClick]);
                connect.AddRange([DoubleClick, GoogleSyndication]);
                frame.Add(GoogleTagManager);
            }
        }

        if (meta.IsActive)
        {
            script.Add(MetaScripts);
            image.Add(MetaEvents);
            connect.Add(MetaEvents);
        }

        ScriptSources = script;
        ImageSources = image;
        ConnectSources = connect;
        FrameSources = frame;
    }

    /// <summary>Gets the sources for <c>script-src</c> or <c>script-src-elem</c>: where the tag scripts load from.</summary>
    public IReadOnlyList<string> ScriptSources { get; }

    /// <summary>Gets the sources for <c>img-src</c>: where the tags request images to send measurements.</summary>
    public IReadOnlyList<string> ImageSources { get; }

    /// <summary>Gets the sources for <c>connect-src</c>: where the tags send measurements with <c>fetch</c> or a beacon.</summary>
    public IReadOnlyList<string> ConnectSources { get; }

    /// <summary>Gets the sources for <c>frame-src</c>, which only the Google tag with <see cref="GoogleTagOptions.AdvertisingSignals" /> needs.</summary>
    public IReadOnlyList<string> FrameSources { get; }
}
