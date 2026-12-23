namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Settings of the Google Analytics 4 target that <see cref="Ga4ConversionBuilderExtensions.AddGa4"/> adds, named after its connection
/// name and checked when the host starts. The measurement id, the API secret and optionally the region come from the connection string.
/// </summary>
public sealed class Ga4ConversionTargetOptions
{
    private Uri? _endpoint;

    /// <summary>The Measurement Protocol collection address, <c>https://www.google-analytics.com/mp/collect</c>.</summary>
    public static Uri DefaultEndpoint { get; } = new("https://www.google-analytics.com/mp/collect");

    /// <summary>The Measurement Protocol collection address that Google documents for collection in the EU, <c>https://region1.google-analytics.com/mp/collect</c>.</summary>
    public static Uri EuEndpoint { get; } = new("https://region1.google-analytics.com/mp/collect");

    /// <summary>
    /// Gets or sets the collection address: an absolute https address without user info, query or fragment. Until it is set, it is
    /// <see cref="EuEndpoint"/> when the connection string has <c>Region=EU</c> and <see cref="DefaultEndpoint"/> otherwise. An address
    /// set here wins over the region of the connection string.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Uri Endpoint
    {
        get => _endpoint ?? (Eu ? EuEndpoint : DefaultEndpoint);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _endpoint = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether events go to Google's validation server, the path <c>/debug/mp/collect</c> on the host of
    /// <see cref="Endpoint"/>, <see langword="false"/> by default. The validation server checks a request and records nothing, so no
    /// event sent this way reaches a report: use it while developing only.
    /// </summary>
    public bool UseValidationServer { get; set; }

    /// <summary>Gets or sets a value indicating whether the connection string asks for collection in the EU.</summary>
    internal bool Eu { get; set; }

    /// <summary>Gets or sets the connection string read from the configuration, which <see cref="Ga4Connection"/> parses.</summary>
    internal string? ConnectionString { get; set; }
}
