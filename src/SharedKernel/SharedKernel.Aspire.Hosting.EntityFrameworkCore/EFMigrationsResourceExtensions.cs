using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>
/// Provides extension methods that add the Entity Framework Core migrations of a database to the application model.
/// </summary>
public static class EFMigrationsResourceExtensions
{
    /// <summary>
    /// Applies the migrations of one context before <paramref name="startupProject"/> starts, and publishes them as a
    /// migration bundle and an idempotent SQL script. Call it once for each context that owns a schema.
    /// </summary>
    /// <typeparam name="T">The type of the startup project resource.</typeparam>
    /// <param name="startupProject">
    /// The EF Core startup project. It must reference the migrations project and <c>Microsoft.EntityFrameworkCore.Design</c>.
    /// </param>
    /// <param name="name">The name of the migrations resource, which is also the file name of the bundle and the script.</param>
    /// <param name="migrationsProjectPath">The path of the project that holds the migrations, relative to the AppHost directory.</param>
    /// <param name="contextTypeName">The full name of the context type.</param>
    /// <param name="database">The database that the migrations change.</param>
    /// <returns>The startup project, which waits until the migrations are applied.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="startupProject"/> or <paramref name="database"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="name"/>, <paramref name="migrationsProjectPath"/> or <paramref name="contextTypeName"/> is
    /// <see langword="null"/>, empty, or white-space.
    /// </exception>
    /// <remarks>
    /// A run applies the migrations with <c>dotnet ef database update</c> once the database is healthy. Publishing applies
    /// nothing: <c>aspire publish</c> writes <c>efmigrations/{name}</c> and <c>efmigrations/{name}.sql</c>. The deployment manifest
    /// lists neither the migrations nor the tool that builds them.
    /// </remarks>
    public static IResourceBuilder<T> WithEFMigrations<T>(
        this IResourceBuilder<T> startupProject,
        [ResourceName] string name,
        string migrationsProjectPath,
        string contextTypeName,
        IResourceBuilder<IResourceWithConnectionString> database)
        where T : class, IDotnetProgramResource, IResourceWithWaitSupport
    {
        ArgumentNullException.ThrowIfNull(startupProject);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(migrationsProjectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(contextTypeName);
        ArgumentNullException.ThrowIfNull(database);

        var migrations = startupProject
            .AddEFMigrations(name, contextTypeName, static tool => tool.ExcludeFromManifest())
            .WithMigrationsProject(migrationsProjectPath)
            .WithReference(database)
            .WaitFor(database)
            .RunDatabaseUpdateOnStart()
            .PublishAsMigrationScript()
            .PublishAsMigrationBundle()
            .ExcludeFromManifest();
        IsolateEnvironmentCallbacks(startupProject.Resource);

        return startupProject.WaitForCompletion(migrations);
    }

    // AddEFMigrations puts the callback objects of the startup project on the migration tool as well, and each object keeps
    // its first result, so the startup project would start without the values that the tool evaluated first. Remove this
    // when the referenced Aspire.Hosting.EntityFrameworkCore version no longer shares them.
    private static void IsolateEnvironmentCallbacks(IResource startupProject)
    {
        for (var index = 0; index < startupProject.Annotations.Count; index++)
        {
            if (startupProject.Annotations[index] is EnvironmentCallbackAnnotation shared)
            {
                startupProject.Annotations[index] = new EnvironmentCallbackAnnotation(shared.Callback);
            }
        }
    }
}
