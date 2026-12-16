using Aspire.Hosting.ApplicationModel;
using SharedKernel.AspNetCore;

namespace Aspire.Hosting;

/// <summary>Carries the planned HTTP maintenance switch of the AppHost to its projects, and keeps their dependencies from blocking it.</summary>
public static class HttpMaintenanceAppHostExtensions
{
    /// <summary>Gets whether the AppHost runs locally with planned HTTP maintenance on (<see cref="HttpMaintenanceConfiguration.EnabledKey"/>).</summary>
    /// <param name="builder">The distributed application builder.</param>
    /// <returns><see langword="true"/> in run mode when the switch is set to <c>true</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The switch is set to something other than <c>true</c> or <c>false</c>.</exception>
    public static bool RunsInHttpMaintenance(this IDistributedApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.ExecutionContext.IsRunMode &&
            HttpMaintenanceConfiguration.IsEnabled(builder.Configuration[HttpMaintenanceConfiguration.EnabledKey]);
    }

    /// <summary>Switches the project to planned HTTP maintenance when the AppHost runs in it, and leaves it alone otherwise.</summary>
    /// <typeparam name="T">The resource type.</typeparam>
    /// <param name="builder">The resource.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static IResourceBuilder<T> WithHttpMaintenanceWhenConfigured<T>(this IResourceBuilder<T> builder)
        where T : IResourceWithEnvironment
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.ApplicationBuilder.RunsInHttpMaintenance()
            ? builder.WithEnvironment(HttpMaintenanceConfiguration.EnabledEnvironmentVariable, "true")
            : builder;
    }

    /// <summary>
    /// Waits for a dependency to be healthy, or only to have started while the AppHost runs in planned HTTP maintenance, so that the
    /// dependent project can still report its own maintenance page.
    /// </summary>
    /// <typeparam name="T">The resource type of the dependent.</typeparam>
    /// <param name="builder">The dependent resource.</param>
    /// <param name="dependency">The resource that the dependent calls.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="dependency"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// A dependency in maintenance answers every request except its health endpoint with 503 and reports itself unhealthy, so a plain
    /// <c>WaitFor</c> would never release the dependent.
    /// </remarks>
    public static IResourceBuilder<T> WaitForHttpDependency<T>(this IResourceBuilder<T> builder, IResourceBuilder<IResource> dependency)
        where T : IResourceWithWaitSupport
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(dependency);

        return builder.ApplicationBuilder.RunsInHttpMaintenance() ? builder.WaitForStart(dependency) : builder.WaitFor(dependency);
    }
}
