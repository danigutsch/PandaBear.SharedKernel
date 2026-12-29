namespace SharedKernel.Backups.Restic;

/// <summary>An entry of <c>exclusions</c> in the catalog: a pattern that the backup leaves out, and why that is acceptable.</summary>
/// <param name="Platform">The platform of the backup.</param>
/// <param name="Pattern">The pattern, exactly as the backup has it.</param>
/// <param name="Reason">Why the backup leaves it out.</param>
/// <param name="Recovery">How a new machine gets it back.</param>
internal sealed record BackupCatalogExclusion(string Platform, string Pattern, string Reason, string Recovery)
{
    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    public string? Problem => this switch
    {
        _ when Platform is not (BackupPlatform.Linux or BackupPlatform.Windows) => "platform must be linux or windows.",
        _ when ExcludePattern.Problem(Pattern, Platform) is { } pattern => "pattern " + pattern,
        _ when !BackupRules.IsText(Reason, 1024) => "reason must be one line of text.",
        _ when !BackupRules.IsText(Recovery, 1024) => "recovery must be one line of text.",
        _ => null,
    };
}
