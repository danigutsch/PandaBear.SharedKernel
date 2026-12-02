namespace SharedKernel.Secrets;

/// <summary>Public metadata of an encrypted file. No plaintext or private identity is read.</summary>
/// <param name="Kind">The format of the encrypted file.</param>
/// <param name="Rule">The first SOPS creation rule that applies, when there is one.</param>
/// <param name="Recipients">The recipient labels from SOPS metadata. Standalone age files do not expose comparable labels.</param>
public sealed record SecretFileMetadata(SecretFileKind Kind, SopsCreationRule? Rule, SopsFileRecipients? Recipients);
