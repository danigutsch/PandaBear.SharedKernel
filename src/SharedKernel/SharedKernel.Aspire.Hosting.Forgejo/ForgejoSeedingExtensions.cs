using System.Text.RegularExpressions;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace Aspire.Hosting;

/// <summary>Gives a local Forgejo an administrator and repositories with files and issues, for development and tests.</summary>
/// <remarks>A publish is not changed: an operator creates the accounts and repositories of a deployed server.</remarks>
public static partial class ForgejoSeedingExtensions
{
    private const string NameVariable = "SHAREDKERNEL_ADMINISTRATOR_NAME";
    private const string PasswordVariable = "SHAREDKERNEL_ADMINISTRATOR_PASSWORD";

    // The image runs its setup and then this command instead of the server. A kept account gets the current password.
    private const string StartCommand = $$"""
        forgejo migrate && { forgejo admin user create --admin --username "${{NameVariable}}" --password "${{PasswordVariable}}" --email "${{NameVariable}}@example.invalid" --must-change-password=false || forgejo admin user change-password --username "${{NameVariable}}" --password "${{PasswordVariable}}" --must-change-password=false; } && exec forgejo web
        """;

    /// <summary>Creates an administrator account before the local server starts.</summary>
    /// <param name="builder">The Forgejo resource.</param>
    /// <param name="username">The account name: ASCII letters, digits, <c>-</c>, <c>_</c> and <c>.</c>, starting with a letter or digit.</param>
    /// <param name="password">The password. By default one is generated and kept in the user secrets of the AppHost.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="username"/> is not a valid account name.</exception>
    /// <exception cref="InvalidOperationException">The server has an administrator already.</exception>
    public static IResourceBuilder<ForgejoResource> WithAdministrator(
        this IResourceBuilder<ForgejoResource> builder, string username, IResourceBuilder<ParameterResource>? password = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (string.IsNullOrEmpty(username) || !AccountName().IsMatch(username))
        {
            throw new ArgumentException("Expected ASCII letters, digits, '-', '_' and '.', starting with a letter or digit.", nameof(username));
        }

        var resource = builder.Resource;
        if (resource.AdministratorName is not null)
        {
            throw new InvalidOperationException($"Forgejo resource '{resource.Name}' has the administrator '{resource.AdministratorName}' already.");
        }

        resource.AdministratorName = username;
        resource.AdministratorPassword = password?.Resource
            ?? ParameterResourceBuilderExtensions.CreateDefaultPasswordParameter(builder.ApplicationBuilder, $"{resource.Name}-password", special: false);
        return builder.ApplicationBuilder.ExecutionContext.IsPublishMode
            ? builder
            : builder.WithEnvironment(NameVariable, username)
                .WithEnvironment(context => context.EnvironmentVariables[PasswordVariable] = resource.AdministratorPassword)
                .WithArgs("/bin/sh", "-c", StartCommand);
    }

    /// <summary>Adds a repository that the administrator owns and that starts with the files of a folder.</summary>
    /// <param name="builder">The Forgejo resource, with an administrator.</param>
    /// <param name="name">The name of the resource and of the repository.</param>
    /// <param name="sourceFolder">The folder; a relative path is resolved against the AppHost directory.</param>
    /// <returns>The repository resource.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> or <paramref name="sourceFolder"/> is blank.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="InvalidOperationException">The server has no administrator.</exception>
    /// <remarks>
    /// <para>
    /// The repository is set up when the server is ready, and only when it has no commit, so a kept server is not changed. The files become
    /// one commit on <c>main</c>: hidden files are included; links and the folders <c>.git</c>, <c>bin</c> and <c>obj</c> are not, and
    /// files lose their executable bit.
    /// </para>
    /// <para>
    /// A resource that uses the repository gets its address, name and an access token with <c>WithReference</c>, and can wait for it with
    /// <c>WaitFor</c>. Each AppHost run issues a new token. In a publish there is none, so add the reference in run mode only.
    /// </para>
    /// </remarks>
    public static IResourceBuilder<ForgejoRepositoryResource> AddRepository(this IResourceBuilder<ForgejoResource> builder, [ResourceName] string name, string sourceFolder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFolder);
        var owner = builder.Resource.AdministratorName
            ?? throw new InvalidOperationException($"Call {nameof(WithAdministrator)} on Forgejo resource '{builder.Resource.Name}' first: the administrator owns its repositories.");

        var application = builder.ApplicationBuilder;
        var folder = Path.GetFullPath(sourceFolder, application.AppHostDirectory);
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The source folder '{folder}' of the Forgejo repository '{name}' does not exist.");
        }

        var resource = new ForgejoRepositoryResource(name, owner, folder, builder.Resource);
        var repository = application.AddResource(resource)
            .WithParentRelationship(builder)
            .ExcludeFromManifest()
            .WithInitialState(new CustomResourceSnapshot { ResourceType = "ForgejoRepository", State = KnownResourceStates.Waiting, Properties = [] });
        if (application.ExecutionContext.IsRunMode)
        {
            application.Services.AddHttpClient(ForgejoSeeder.HttpClientName).RedactLoggedHeaders(static _ => true);
            application.Eventing.Subscribe<ResourceReadyEvent>(builder.Resource, (ready, ct) =>
            {
                var services = ready.Services;
                var seeder = new ForgejoSeeder(
                    services.GetRequiredService<ResourceNotificationService>(),
                    services.GetRequiredService<ResourceLoggerService>(),
                    services.GetRequiredService<IHttpClientFactory>());
                _ = Task.Run(async () => await seeder.Seed(resource, ct).ConfigureAwait(false), CancellationToken.None);
                return Task.CompletedTask;
            });
        }
        else
        {
            resource.Token.Fail();
        }

        return repository;
    }

    /// <summary>Adds an issue that the repository starts with.</summary>
    /// <param name="builder">The repository.</param>
    /// <param name="issue">The issue.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="issue"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The author is not a valid account name.</exception>
    public static IResourceBuilder<ForgejoRepositoryResource> WithIssue(this IResourceBuilder<ForgejoRepositoryResource> builder, ForgejoSeedIssue issue)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(issue);
        if (issue.Author is { } author && !AccountName().IsMatch(author))
        {
            throw new ArgumentException($"The author '{author}' is not a valid account name.", nameof(issue));
        }

        builder.Resource.Issues.Add(issue);
        return builder;
    }

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]*\z")]
    private static partial Regex AccountName();
}
