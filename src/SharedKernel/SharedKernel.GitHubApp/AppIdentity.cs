using System.Security.Cryptography;

namespace SharedKernel.GitHubApp;

/// <summary>A GitHub App installation together with the private key that signs its JSON Web Tokens. Disposing it releases the key.</summary>
public sealed class AppIdentity : IDisposable
{
    /// <summary>Creates the identity; <see cref="CredentialFiles.Load"/> is the way to get one.</summary>
    internal AppIdentity(AppCredentials credentials, RSA key)
    {
        Credentials = credentials;
        Key = key;
    }

    /// <summary>Gets the App and installation ids.</summary>
    public AppCredentials Credentials { get; }

    /// <summary>Gets the key that signs the JSON Web Tokens.</summary>
    internal RSA Key { get; }

    /// <inheritdoc />
    public void Dispose() => Key.Dispose();
}
