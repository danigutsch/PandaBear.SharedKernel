using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

namespace Aspire.Hosting;

/// <summary>Publishes a .NET project of the AppHost as a container image with a release tag when the AppHost is told to.</summary>
public static class DotnetProjectReleasePublishingExtensions
{
    /// <summary>
    /// Publishes the project as a Dockerfile-built image with the configured tag and registry, and passes the deployment version and
    /// source revision to it, when the AppHost publishes and the tag is configured. Does nothing in run mode or without a tag.
    /// </summary>
    /// <param name="project">The project resource.</param>
    /// <param name="configure">Optional changes to the configuration keys and variable names.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A key or variable name is blank.</exception>
    public static IResourceBuilder<DotnetProjectResource> WithReleasePublishing(
        this IResourceBuilder<DotnetProjectResource> project,
        Action<ReleasePublishingOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(project);

        var options = new ReleasePublishingOptions();
        configure?.Invoke(options);
        options.Validate();

        var builder = project.ApplicationBuilder;
        if (builder.ExecutionContext.IsRunMode)
        {
            return project;
        }

        var imageTag = builder.Configuration[options.ImageTagKey];
        if (string.IsNullOrWhiteSpace(imageTag))
        {
            return project;
        }

        var registry = builder.Configuration[options.RegistryKey];
        var deploymentVersion = builder.Configuration[options.DeploymentVersionKey];
        var sourceRevision = builder.Configuration[options.SourceRevisionKey];

        if (!string.IsNullOrWhiteSpace(deploymentVersion))
        {
            project.WithEnvironment(options.DeploymentVersionVariable, deploymentVersion);
        }

        if (!string.IsNullOrWhiteSpace(sourceRevision))
        {
            project.WithEnvironment(options.SourceRevisionVariable, sourceRevision);
        }

        return project.PublishAsDockerFile(container =>
        {
            container.WithImageTag(imageTag);

            if (!string.IsNullOrWhiteSpace(registry))
            {
                container.WithImageRegistry(registry);
            }
        });
    }
}
