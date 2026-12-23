namespace SharedKernel.GitHubApp;

/// <summary>The two numbers that identify a GitHub App installation.</summary>
/// <param name="AppId">The id of the GitHub App, which is the issuer of its JSON Web Tokens.</param>
/// <param name="InstallationId">The id of the installation of the App on an account or organization.</param>
public sealed record AppCredentials(long AppId, long InstallationId);
