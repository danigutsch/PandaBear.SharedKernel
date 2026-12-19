namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// A repository in a local Forgejo, shown under it and owned by its administrator. It is running once its files and issues are there.
/// Its connection string is <c>Endpoint={server};Repository={owner}/{name};Token={access token}</c>.
/// </summary>
public sealed class ForgejoRepositoryResource : Resource, IResourceWithConnectionString
{
    /// <summary>Initializes the resource.</summary>
    /// <param name="name">The name of the resource and of the repository.</param>
    /// <param name="owner">The account that owns the repository.</param>
    /// <param name="sourceFolder">The absolute path of the folder that the repository starts with.</param>
    /// <param name="forgejo">The server.</param>
    internal ForgejoRepositoryResource(string name, string owner, string sourceFolder, ForgejoResource forgejo)
        : base(name)
    {
        Owner = owner;
        SourceFolder = sourceFolder;
        Forgejo = forgejo;
        Token = new ForgejoAccessToken(name);
    }

    /// <summary>Gets the server.</summary>
    public ForgejoResource Forgejo { get; }

    /// <summary>Gets the account that owns the repository.</summary>
    public string Owner { get; }

    /// <summary>Gets the absolute path of the folder that the repository starts with.</summary>
    public string SourceFolder { get; }

    /// <summary>Gets the server address, the repository and an access token that can write to the owner's repositories and issues.</summary>
    /// <remarks>The token is issued when the repository is complete, so reading the value waits for that. It fails when setting up failed, and in a publish.</remarks>
    public ReferenceExpression ConnectionStringExpression =>
        ReferenceExpression.Create($"Endpoint={Forgejo.HttpEndpoint.Property(EndpointProperty.Url)};Repository={Owner}/{Name};Token={Token}");

    /// <summary>Gets the issues that the repository starts with.</summary>
    internal List<ForgejoSeedIssue> Issues { get; } = [];

    /// <summary>Gets the webhooks.</summary>
    internal List<ForgejoWebhook> Webhooks { get; } = [];

    /// <summary>Gets the access token.</summary>
    internal ForgejoAccessToken Token { get; }
}
