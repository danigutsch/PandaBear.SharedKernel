namespace SharedKernel.Backups.Restic;

/// <summary>An entry of <c>seeding</c> in the inventory: where a new device gets an app from.</summary>
/// <param name="Name">The name.</param>
/// <param name="Source">The HTTPS address.</param>
/// <param name="Method"><c>server</c>, <c>artifact</c>, or <c>manual</c>.</param>
/// <param name="Note">What else to know, or <see langword="null"/>.</param>
internal sealed record BackupCatalogSeeding(string Name, string Source, string Method, string? Note = null)
{
    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    public string? Problem => this switch
    {
        _ when !BackupRules.IsText(Name, 128) => "name must be one line of at most 128 characters.",
        _ when !IsAddress(Source) => "source must be an absolute https address without user information.",
        { Method: not ("server" or "artifact" or "manual") } => "method must be server, artifact, or manual.",
        { Note: not null } when !BackupRules.IsText(Note, 1024) => "note must be one line of text.",
        _ => null,
    };

    private static bool IsAddress(string source) =>
        BackupRules.IsText(source, 2048)
        && !source.Any(char.IsWhiteSpace)
        && Uri.TryCreate(source, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0;
}
