using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>
/// What the last delivery of credentials was: the revision that the caller gave and a digest of the declaration. It has no value, no digest
/// of one, and no length, so it cannot help to guess a short secret.
/// </summary>
/// <param name="Version">The version of the format.</param>
/// <param name="Revision">The revision of the encrypted document.</param>
/// <param name="Declaration">The digest of the declaration, which is public.</param>
internal sealed record GitCredentialsReceipt(int Version, string Revision, string Declaration)
{
    /// <summary>Describes a delivery of the declared credentials.</summary>
    public static GitCredentialsReceipt Of(GitCredentialsDeclaration declaration, string revision) => new(
        1,
        revision,
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(declaration, WorkstationJsonContext.Default.GitCredentialsDeclaration)))));

    /// <summary>Returns the receipt as the content of its file.</summary>
    public byte[] ToBytes() => [.. JsonSerializer.SerializeToUtf8Bytes(this, WorkstationJsonContext.Default.GitCredentialsReceipt), .. "\n"u8];
}
