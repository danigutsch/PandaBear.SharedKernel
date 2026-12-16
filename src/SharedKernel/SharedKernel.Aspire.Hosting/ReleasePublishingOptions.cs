namespace Aspire.Hosting;

/// <summary>Names the AppHost settings that switch a .NET project to a release container image, and the variables that it passes on.</summary>
public sealed class ReleasePublishingOptions
{
    /// <summary>Gets or sets the configuration key of the image tag. Publishing is on only when it has a value.</summary>
    public string ImageTagKey { get; set; } = "ASPIRE_CONTAINER_IMAGE_TAG";

    /// <summary>Gets or sets the configuration key of the image registry, which is optional.</summary>
    public string RegistryKey { get; set; } = "ASPIRE_CONTAINER_REGISTRY";

    /// <summary>Gets or sets the configuration key of the deployment version, which is optional.</summary>
    public string DeploymentVersionKey { get; set; } = "ASPIRE_DEPLOYMENT_VERSION";

    /// <summary>Gets or sets the configuration key of the source revision, which is optional.</summary>
    public string SourceRevisionKey { get; set; } = "ASPIRE_SOURCE_REVISION";

    /// <summary>Gets or sets the variable that carries the deployment version into the container.</summary>
    public string DeploymentVersionVariable { get; set; } = "DEPLOYMENT_VERSION";

    /// <summary>Gets or sets the variable that carries the source revision into the container.</summary>
    public string SourceRevisionVariable { get; set; } = "SOURCE_REVISION";

    /// <summary>Throws when a required option is missing or out of range.</summary>
    /// <exception cref="ArgumentException">A required option is blank or invalid.</exception>
    internal void Validate()
    {
        foreach (var (name, value) in new[]
        {
            (nameof(ImageTagKey), ImageTagKey), (nameof(RegistryKey), RegistryKey), (nameof(DeploymentVersionKey), DeploymentVersionKey),
            (nameof(SourceRevisionKey), SourceRevisionKey), (nameof(DeploymentVersionVariable), DeploymentVersionVariable),
            (nameof(SourceRevisionVariable), SourceRevisionVariable),
        })
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        }
    }
}
