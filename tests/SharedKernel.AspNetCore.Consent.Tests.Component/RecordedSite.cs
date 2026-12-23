using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Starts test sites whose decisions go to a consent record store.</summary>
internal static class RecordedSite
{
    /// <summary>The notice version of the sites.</summary>
    public const string NoticeVersion = "2.1_pt-BR";

    /// <summary>Starts a site with a theme and a statistics feature, a fixed clock and the given store.</summary>
    /// <typeparam name="TStore">The store.</typeparam>
    /// <param name="configure">More consent settings.</param>
    /// <returns>The started site.</returns>
    public static async Task<ConsentTestApp> Start<TStore>(Action<ConsentOptions>? configure = null)
        where TStore : class, IConsentRecordStore =>
        await ConsentTestApp.Start(
            declarations: TestFeatures.ThemeAndStats,
            configure: options =>
            {
                options.NoticeVersion = NoticeVersion;
                configure?.Invoke(options);
            },
            register: static services =>
            {
                services.AddSingleton<TimeProvider, FixedClock>();
                services.AddConsentRecordStore<TStore>();
            });

    /// <summary>Gets the records that the in-memory store of a site holds.</summary>
    /// <param name="app">The site.</param>
    /// <returns>The records.</returns>
    public static IReadOnlyList<ConsentRecord> Records(ConsentTestApp app) =>
        ((InMemoryConsentRecordStore)app.Services.GetRequiredService<IConsentRecordStore>()).Records;

    /// <summary>Gets the current catalog version of a site.</summary>
    /// <param name="app">The site.</param>
    /// <returns>The version.</returns>
    public static string Version(ConsentTestApp app) => app.Services.GetRequiredService<PrivacyCatalog>().Version;
}
