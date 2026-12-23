namespace SharedKernel.Blazor.Consent;

/// <summary>The settings of the <see cref="GoogleTag" /> component. Without a <see cref="MeasurementId" /> the component renders nothing.</summary>
public sealed class GoogleTagOptions
{
    /// <summary>Gets the default <see cref="WaitForUpdate" />, 500 milliseconds.</summary>
    public static TimeSpan DefaultWaitForUpdate { get; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Gets the longest <see cref="WaitForUpdate" />, ten seconds.</summary>
    public static TimeSpan MaximumWaitForUpdate { get; } = TimeSpan.FromSeconds(10);

    /// <summary>Gets or sets the Google tag id, such as <c>G-ABC123XYZ9</c>, or <see langword="null" /> or blank for none. It starts with <c>G-</c>, <c>GT-</c> or <c>AW-</c> and has 4 to 20 upper-case letters or digits.</summary>
    public string? MeasurementId { get; set; }

    /// <summary>Gets or sets how long Google waits for an <c>update</c> before it uses the default, 500 milliseconds by default, at most ten seconds.</summary>
    public TimeSpan WaitForUpdate { get; set; } = DefaultWaitForUpdate;

    /// <summary>
    /// Gets or sets a value indicating whether Marketing consent also grants <c>ad_storage</c>, <c>ad_user_data</c> and
    /// <c>ad_personalization</c> (Google's ads signals), and the catalog declares them as Marketing. Off by default: only
    /// Analytics consent grants <c>analytics_storage</c>.
    /// </summary>
    public bool AdvertisingSignals { get; set; }

    /// <summary>Gets the defaults of some regions, which replace the global default of denying everything. Empty by default: denied everywhere.</summary>
    public IList<GoogleRegionDefault> RegionDefaults { get; } = [];

    /// <summary>Gets a value indicating whether an id is set.</summary>
    internal bool IsActive => !string.IsNullOrWhiteSpace(MeasurementId);

    /// <summary>Checks the settings.</summary>
    /// <returns>What is wrong, without the value, or <see langword="null" />.</returns>
    internal string? Problem()
    {
        if (IsActive && !TagValue.IsGoogleTagId(MeasurementId))
        {
            return "MeasurementId is not a Google tag id such as 'G-ABC123XYZ9'.";
        }

        if (WaitForUpdate < TimeSpan.Zero || WaitForUpdate > MaximumWaitForUpdate)
        {
            return "WaitForUpdate is not between zero and ten seconds.";
        }

        return RegionDefaults.Any(static region => region is null) ? "A region default is null." : null;
    }
}
