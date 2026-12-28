using SharedKernel.InfrastructureInventory;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// An entry of <c>proofs</c>: a file that a restored snapshot must hold. Without an expectation the file must only not be empty.
/// </summary>
/// <param name="Path">The file, relative to the root of the backup, with <c>/</c> separators.</param>
/// <param name="Sha256">The SHA-256 that the file must have, or <see langword="null"/>.</param>
/// <param name="SyncthingDevice">
/// The Syncthing device ID that must derive from the file, which is then a PEM certificate, or <see langword="null"/>.
/// </param>
/// <param name="Content">The format whose syntax the file must have: <c>json</c>, <c>jsonc</c>, or <c>xml</c>, or <see langword="null"/>.</param>
/// <param name="EqualsFile">The file, relative to the repository root, that has the same bytes, or <see langword="null"/>.</param>
public sealed record RestoreProofDeclaration(
    string Path, string? Sha256 = null, string? SyncthingDevice = null, string? Content = null, string? EqualsFile = null)
{
    private const string Punctuation = ".-_/ ";

    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        // WHY: restic reads the path as a pattern, so only characters that match themselves are allowed.
        _ when !RepositoryPath.IsValid(Path)
            || !Path.All(static character => char.IsAsciiLetterOrDigit(character) || Punctuation.Contains(character, StringComparison.Ordinal)) =>
            "path must be a relative path of letters, digits, spaces, and .-_/ characters.",
        _ when Expectations.Count(static expectation => expectation is not null) > 1 => "sha256, syncthingDevice, content, and equalsFile exclude each other.",
        { Sha256: not null } when !BackupRules.IsSha256(Sha256) => "sha256 must be 64 hexadecimal digits.",
        { SyncthingDevice: { } device } when !SyncthingDeviceId.IsValid(device) => "syncthingDevice must be a Syncthing device ID.",
        { Content: not null } when !RestoredContent.IsFormat(Content) => "content must be json, jsonc, or xml.",
        { EqualsFile: not null } when !RepositoryPath.IsValid(EqualsFile) => "equalsFile must be a path relative to the repository root.",
        _ => null,
    };

    private string?[] Expectations => [Sha256, SyncthingDevice, Content, EqualsFile];
}
