namespace SharedKernel.Workstation;

/// <summary>
/// Which encrypted file has the document of each section that needs one. <see cref="WorkstationConverge"/> passes it to its caller, which
/// decrypts. The single steps get their document from their caller and do not use it.
/// </summary>
/// <param name="privateFiles">Optional. The document of <c>privateFiles</c>.</param>
/// <param name="sshClient">Optional. The document of <c>sshClient</c>.</param>
/// <param name="authorizedKeys">Optional. The document of <c>authorizedKeys</c>.</param>
public sealed class DocumentsDeclaration(
    DocumentDeclaration? privateFiles = null, DocumentDeclaration? sshClient = null, DocumentDeclaration? authorizedKeys = null)
{
    /// <summary>Gets the document of <c>privateFiles</c>, or <see langword="null"/>.</summary>
    public DocumentDeclaration? PrivateFiles { get; } = privateFiles;

    /// <summary>Gets the document of <c>sshClient</c>, or <see langword="null"/>.</summary>
    public DocumentDeclaration? SshClient { get; } = sshClient;

    /// <summary>Gets the document of <c>authorizedKeys</c>, or <see langword="null"/>.</summary>
    public DocumentDeclaration? AuthorizedKeys { get; } = authorizedKeys;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => (PrivateFiles?.Problem, SshClient?.Problem, AuthorizedKeys?.Problem) switch
    {
        ({ } problem, _, _) => $"privateFiles.{problem}",
        (_, { } problem, _) => $"sshClient.{problem}",
        (_, _, { } problem) => $"authorizedKeys.{problem}",
        _ => null,
    };
}
