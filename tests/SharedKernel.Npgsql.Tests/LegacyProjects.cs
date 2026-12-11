namespace SharedKernel.Npgsql.Tests;

/// <summary>Adds projects through the obsolete <c>AddProject</c>, for behavior that consumers who still call it rely on.</summary>
internal static class LegacyProjects
{
    /// <summary>Adds the test application as a legacy <see cref="ProjectResource"/>.</summary>
    /// <param name="builder">The AppHost builder.</param>
    /// <param name="name">The resource name.</param>
    /// <returns>The project builder.</returns>
    internal static IResourceBuilder<ProjectResource> AddTestApp(IDistributedApplicationBuilder builder, string name)
    {
#pragma warning disable CS0618 // Only the obsolete AddProject creates the legacy ProjectResource that these consumers still use.
        return builder.AddProject(name, RepositoryProjects.TestApp);
#pragma warning restore CS0618
    }
}
