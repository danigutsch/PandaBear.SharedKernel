namespace SharedKernel.Workstation;

/// <summary>
/// Which encrypted file or vault item has the document of each section that needs one. <see cref="WorkstationConverge"/> passes it to its
/// caller, which reads them. The single steps get their document from their caller and do not use it.
/// </summary>
/// <param name="privateFiles">Optional. The document of <c>privateFiles</c>.</param>
/// <param name="sshClient">Optional. The document of <c>sshClient</c>.</param>
/// <param name="authorizedKeys">Optional. The document of <c>authorizedKeys</c>.</param>
/// <param name="gitCredentials">Optional. The document of <c>gitCredentials</c>.</param>
public sealed class DocumentsDeclaration(
    DocumentDeclaration? privateFiles = null,
    DocumentDeclaration? sshClient = null,
    DocumentDeclaration? authorizedKeys = null,
    DocumentDeclaration? gitCredentials = null)
{
    /// <summary>Gets the document of <c>privateFiles</c>, or <see langword="null"/>.</summary>
    public DocumentDeclaration? PrivateFiles { get; } = privateFiles;

    /// <summary>Gets the document of <c>sshClient</c>, or <see langword="null"/>.</summary>
    public DocumentDeclaration? SshClient { get; } = sshClient;

    /// <summary>Gets the document of <c>authorizedKeys</c>, or <see langword="null"/>.</summary>
    public DocumentDeclaration? AuthorizedKeys { get; } = authorizedKeys;

    /// <summary>Gets the document of <c>gitCredentials</c>, or <see langword="null"/>.</summary>
    public DocumentDeclaration? GitCredentials { get; } = gitCredentials;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => (PrivateFiles?.Problem, SshClient?.Problem, AuthorizedKeys?.Problem, GitCredentials?.Problem) switch
    {
        ({ } problem, _, _, _) => $"privateFiles.{problem}",
        (_, { } problem, _, _) => $"sshClient.{problem}",
        (_, _, { } problem, _) => $"authorizedKeys.{problem}",
        (_, _, _, { } problem) => $"gitCredentials.{problem}",
        _ => null,
    };
}
