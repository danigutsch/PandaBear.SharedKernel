namespace SharedKernel.Workstation;

/// <summary>The documents that a caller of <see cref="WorkstationConverge"/> read for one run. The run disposes them when it ends.</summary>
public sealed class ConvergeDocuments : IDisposable
{
    /// <summary>Gets the document of <c>privateFiles</c>, or <see langword="null"/> when it was not asked for.</summary>
    public ConvergeDocument? PrivateFiles { get; init; }

    /// <summary>Gets the document of <c>sshClient</c>, or <see langword="null"/> when it was not asked for.</summary>
    public ConvergeDocument? SshClient { get; init; }

    /// <summary>Gets the document of <c>authorizedKeys</c>, or <see langword="null"/> when it was not asked for.</summary>
    public ConvergeDocument? AuthorizedKeys { get; init; }

    /// <summary>Gets the document of <c>gitCredentials</c>, or <see langword="null"/> when it was not asked for.</summary>
    public ConvergeDocument? GitCredentials { get; init; }

    /// <summary>Overwrites the decrypted text of every document.</summary>
    public void Dispose()
    {
        PrivateFiles?.Dispose();
        SshClient?.Dispose();
        AuthorizedKeys?.Dispose();
        GitCredentials?.Dispose();
    }
}
