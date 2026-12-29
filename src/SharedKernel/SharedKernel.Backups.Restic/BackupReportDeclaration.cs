namespace SharedKernel.Backups.Restic;

/// <summary>
/// The <c>report</c> section: the report of a backup that <c>backups report</c> checks, such as <c>last-run.json</c> of the scheduled Windows
/// backup. The path can be of any host that can read the file.
/// </summary>
/// <param name="path">The absolute path of the report on the host that checks it.</param>
/// <param name="maxAgeDays">The largest age of the report in days, or <see langword="null"/> for <c>maxAgeDays</c> of the file.</param>
/// <param name="notifyAddress">The HTTPS address that gets the problem, or <see langword="null"/>.</param>
/// <param name="notifyUser">The user name for the address, or <see langword="null"/>.</param>
public sealed class BackupReportDeclaration(string path, int? maxAgeDays = null, string? notifyAddress = null, string? notifyUser = null)
{
    /// <summary>Gets the path of the report.</summary>
    public string Path { get; } = path;

    /// <summary>Gets the largest age of the report in days, or <see langword="null"/>.</summary>
    public int? MaxAgeDays { get; } = maxAgeDays;

    /// <summary>Gets the address for the problem, or <see langword="null"/>.</summary>
    public string? NotifyAddress { get; } = notifyAddress;

    /// <summary>Gets the user name for the address, or <see langword="null"/>.</summary>
    public string? NotifyUser { get; } = notifyUser;

    /// <summary>Gets the first problem of the section, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !BackupRules.IsText(Path, 1024) => "path must be the path of a file.",
        { MaxAgeDays: < 1 or > BackupsConfiguration.MaxAgeLimit } => "maxAgeDays must be from 1 to 36500.",
        _ => null,
    };
}
