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
/// <param name="Content">
/// The format whose syntax the file must have: <c>json</c>, <c>jsonc</c>, <c>xml</c>, or <c>yaml</c>, or <see langword="null"/>.
/// </param>
/// <param name="EqualsFile">The file, relative to the repository root, that has the same bytes, or <see langword="null"/>.</param>
/// <param name="Member">
/// The member of <paramref name="Content"/> that must have a value, as segments separated by <c>/</c> from the root, or <see langword="null"/>.
/// A <c>*</c> is any member or element, and for XML the last segment can be an attribute such as <c>@id</c>.
/// </param>
/// <param name="MemberOrigin">The HTTPS origin that one value of <paramref name="Member"/> must be an address of, or <see langword="null"/>.</param>
/// <param name="EqualsFileRequired">
/// Whether a difference from <paramref name="EqualsFile"/> fails, which it does with <see langword="null"/> too. With
/// <see langword="false"/> it is only reported.
/// </param>
/// <param name="SyncthingKey">
/// The file, relative to the root of the backup, that must be the private key of the certificate of <paramref name="SyncthingDevice"/>, or
/// <see langword="null"/>.
/// </param>
/// <param name="Reader">
/// The application whose own read command must accept a copy of the file: <c>nuget-sources</c>, <c>zoxide</c>, or
/// <c>flatpak-override</c>, or <see langword="null"/>.
/// </param>
/// <param name="MemberEquals">The text that one value of <paramref name="Member"/> must be exactly, or <see langword="null"/>.</param>
public sealed record RestoreProofDeclaration(
    string Path,
    string? Sha256 = null,
    string? SyncthingDevice = null,
    string? Content = null,
    string? EqualsFile = null,
    string? Member = null,
    string? MemberOrigin = null,
    bool? EqualsFileRequired = null,
    string? SyncthingKey = null,
    string? Reader = null,
    string? MemberEquals = null)
{
    private const int MaxTextLength = 1024;
    private const string Punctuation = ".-_/ ";

    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        // WHY: restic reads the path as a pattern, so only characters that match themselves are allowed.
        _ when !IsIncludePath(Path) => "path must be a relative path of letters, digits, spaces, and .-_/ characters.",
        _ when Expectations.Count(static expectation => expectation is not null) > 1 => "sha256, syncthingDevice, content, equalsFile, and reader exclude each other.",
        { Sha256: not null } when !BackupRules.IsSha256(Sha256) => "sha256 must be 64 hexadecimal digits.",
        { SyncthingDevice: { } device } when !SyncthingDeviceId.IsValid(device) => "syncthingDevice must be a Syncthing device ID.",
        { Content: not null } when !RestoredContent.IsFormat(Content) => "content must be json, jsonc, xml, or yaml.",
        { Member: not null, Content: null } => "member needs content.",
        { Member: { } member } when RestoredMember.Problem(member, Content == RestoredContent.Xml) is { } problem => problem,
        { MemberOrigin: not null, Member: null } => "memberOrigin needs member.",
        { MemberOrigin: { } origin } when RestoredMember.Origin(origin) is null =>
            "memberOrigin must be an https origin without user information, a path, a query, and a fragment.",
        { MemberEquals: not null, Member: null } => "memberEquals needs member.",
        { MemberEquals: not null, MemberOrigin: not null } => "memberOrigin and memberEquals exclude each other.",
        { MemberEquals: { } text } when !BackupRules.IsText(text, MaxTextLength) => "memberEquals must be one line of visible text of at most 1024 characters.",
        { SyncthingKey: not null, SyncthingDevice: null } => "syncthingKey needs syncthingDevice.",
        { SyncthingKey: { } key } when !IsIncludePath(key) || key == Path => "syncthingKey must be another relative path of letters, digits, spaces, and .-_/ characters.",
        { EqualsFileRequired: not null, EqualsFile: null } => "equalsFileRequired needs equalsFile.",
        { Reader: { } reader } when !ApplicationReaders.IsName(reader) => "reader must be nuget-sources, zoxide, or flatpak-override.",
        { Reader: ApplicationReaders.FlatpakOverride } when !ApplicationReaders.IsApplicationId(Path) =>
            "path must end with an application ID, such as org.example.App, for the flatpak-override reader.",
        { EqualsFile: not null } when !RepositoryPath.IsValid(EqualsFile) => "equalsFile must be a path relative to the repository root.",
        _ => null,
    };

    /// <summary>Gets the files that the proof needs from the backup, relative to its root.</summary>
    internal IEnumerable<string> Files => SyncthingKey is null ? [Path] : [Path, SyncthingKey];

    private string?[] Expectations => [Sha256, SyncthingDevice, Content, EqualsFile, Reader];

    /// <summary>Reports whether a value is a relative path of characters that match only themselves in a pattern of restic.</summary>
    private static bool IsIncludePath(string value) =>
        RepositoryPath.IsValid(value)
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || Punctuation.Contains(character, StringComparison.Ordinal));
}
