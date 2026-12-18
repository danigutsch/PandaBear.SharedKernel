using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>
/// Switches the state of a local AppHost between ephemeral and persistent with one setting, and keeps download caches in both modes.
/// </summary>
/// <remarks>
/// State is data that a run creates, such as databases and repositories. A cache holds only what can be downloaded again, such as
/// models and packages. State is ephemeral unless the <see cref="PersistenceKey"/> setting says otherwise, so a fresh clone and a test
/// run start clean.
/// </remarks>
public static class AppHostStorageExtensions
{
    /// <summary>
    /// The AppHost setting that selects the mode: <c>Ephemeral</c> (also when absent or blank) or <c>Persistent</c>, in any casing.
    /// </summary>
    public const string PersistenceKey = "AppHost:Persistence";

    private const string Ephemeral = "Ephemeral";
    private const string Persistent = "Persistent";

    /// <summary>Gets whether state outlives the AppHost: always in a publish, and in a local run when the setting is <c>Persistent</c>.</summary>
    /// <param name="builder">The distributed application builder.</param>
    /// <returns><see langword="true"/> when resources must keep their state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The setting is neither <c>Ephemeral</c> nor <c>Persistent</c>.</exception>
    /// <remarks>The setting is read when this is called, from any AppHost configuration source, such as user secrets or <c>--AppHost:Persistence=Persistent</c>.</remarks>
    public static bool KeepsState(this IDistributedApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.ExecutionContext.IsPublishMode)
        {
            return true;
        }

        var setting = builder.Configuration[PersistenceKey];
        if (string.IsNullOrWhiteSpace(setting) || string.Equals(setting, Ephemeral, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.Equals(setting, Persistent, StringComparison.OrdinalIgnoreCase)
            ? true
            : throw new InvalidOperationException($"The AppHost setting '{PersistenceKey}' must be '{Ephemeral}' or '{Persistent}'.");
    }

    /// <summary>Configures the storage that holds a resource's state, only when state is kept (<see cref="KeepsState"/>).</summary>
    /// <typeparam name="T">The resource type.</typeparam>
    /// <param name="builder">The resource.</param>
    /// <param name="configure">Adds the storage, for example <c>state => state.WithDataVolume()</c>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The setting is neither <c>Ephemeral</c> nor <c>Persistent</c>.</exception>
    /// <remarks>
    /// A default volume name contains a hash of the AppHost path, so every checkout keeps its own state. A server that stores its password
    /// in the volume needs the same password in the next run.
    /// </remarks>
    public static IResourceBuilder<T> WithPersistentState<T>(this IResourceBuilder<T> builder, Action<IResourceBuilder<T>> configure)
        where T : IResource
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        if (builder.ApplicationBuilder.KeepsState())
        {
            configure(builder);
        }

        return builder;
    }

    /// <summary>Mounts a volume for downloads that is kept in both modes and shared by every AppHost that uses the same name.</summary>
    /// <typeparam name="T">The container resource type.</typeparam>
    /// <param name="builder">The container.</param>
    /// <param name="name">The exact volume name. It is not derived from the AppHost path, so another checkout finds the same downloads.</param>
    /// <param name="target">The directory in the container.</param>
    /// <param name="isReadOnly">Whether the container may only read the cache.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> or <paramref name="target"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <remarks>Never put state or secrets in a cache: it survives an ephemeral run and other applications can mount it.</remarks>
    public static IResourceBuilder<T> WithCacheVolume<T>(this IResourceBuilder<T> builder, string name, string target, bool isReadOnly = false)
        where T : ContainerResource
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        return builder.WithVolume(name, target, isReadOnly);
    }
}
