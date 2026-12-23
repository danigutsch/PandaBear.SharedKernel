namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Settings of the Meta Conversions API target that <see cref="MetaConversionBuilderExtensions.AddMeta"/> adds, named after its
/// connection name and checked when the host starts. The dataset id and access token come from the connection string.
/// </summary>
public sealed class MetaConversionTargetOptions
{
    /// <summary>The Graph API version the target calls unless configured otherwise: <c>v26.0</c>, the latest version in Meta's list of Graph API versions.</summary>
    public const string DefaultGraphApiVersion = "v26.0";

    /// <summary>
    /// Gets or sets the Graph API version in the request address, <see cref="DefaultGraphApiVersion"/> by default. <c>v</c>, a major
    /// number, a dot and a minor number. Meta supports every version for at least two years, so move it deliberately.
    /// </summary>
    public string GraphApiVersion { get; set; } = DefaultGraphApiVersion;

    /// <summary>Gets or sets the connection string read from the configuration, which <see cref="MetaConnection"/> parses.</summary>
    internal string? ConnectionString { get; set; }
}
