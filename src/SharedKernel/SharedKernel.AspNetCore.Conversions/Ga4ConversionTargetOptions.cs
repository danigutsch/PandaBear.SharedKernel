namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Settings of the Google Analytics 4 target that <see cref="Ga4ConversionBuilderExtensions.AddGa4"/> adds, named after its connection
/// name and checked when the host starts. The measurement id and API secret come from the connection string.
/// </summary>
public sealed class Ga4ConversionTargetOptions
{
    /// <summary>The Measurement Protocol collection address, <c>https://www.google-analytics.com/mp/collect</c>.</summary>
    public static Uri DefaultEndpoint { get; } = new("https://www.google-analytics.com/mp/collect");

    /// <summary>
    /// Gets or sets the collection address, <see cref="DefaultEndpoint"/> by default. Google documents
    /// <c>https://region1.google-analytics.com/mp/collect</c> for collection in the EU. An absolute https address without user info,
    /// query or fragment.
    /// </summary>
    public Uri Endpoint { get; set; } = DefaultEndpoint;

    /// <summary>Gets or sets the connection string read from the configuration, which <see cref="Ga4Connection"/> parses.</summary>
    internal string? ConnectionString { get; set; }
}
