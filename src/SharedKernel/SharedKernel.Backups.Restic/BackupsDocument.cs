using System.Globalization;

namespace SharedKernel.Backups.Restic;

/// <summary>The JSON shape of <c>.config/sharedkernel-backups.json</c>.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Restic">The pinned restic of the checks.</param>
/// <param name="MaxAgeDays">The largest age in days of a snapshot.</param>
/// <param name="Sources">The backup sources of the current machine.</param>
/// <param name="Fleet">The machines of an encrypted inventory.</param>
/// <param name="WindowsTask">The scheduled backup of a Windows machine.</param>
/// <param name="Report">The report of a backup to check.</param>
internal sealed record BackupsDocument(
    int Version,
    ResticDeclaration? Restic = null,
    int MaxAgeDays = 3,
    IReadOnlyList<BackupSourceDeclaration>? Sources = null,
    FleetDeclaration? Fleet = null,
    WindowsTaskDeclaration? WindowsTask = null,
    BackupReportDeclaration? Report = null)
{
    /// <summary>Gets the first problem of the document, which starts with a JSON path, or <see langword="null"/>.</summary>
    public string? Problem => this switch
    {
        { Version: not 1 } => "version must be 1.",
        { MaxAgeDays: < 1 or > BackupsConfiguration.MaxAgeLimit } => "maxAgeDays must be from 1 to 36500.",
        { Restic: null, Sources.Count: > 0 } => "restic is required with sources.",
        { Restic: null, Fleet: not null } => "restic is required with fleet.",
        { Restic.Problem: { } restic } => "restic." + restic,
        { WindowsTask.Problem: { } task } => "windowsTask." + task,
        { Report.Problem: { } report } => "report." + report,
        _ => SourcesProblem() ?? (Fleet?.Problem is { } fleet ? "fleet." + fleet : null),
    };

    private string? SourcesProblem()
    {
        HashSet<string> names = new(StringComparer.Ordinal);
        for (var index = 0; index < (Sources?.Count ?? 0); index++)
        {
            // WHY: JSON can hold null entries in spite of the type.
            var problem = (BackupSourceDeclaration?)Sources![index] is { } source
                ? source.Problem ?? (names.Add(source.Name) ? null : "name is used more than once.")
                : "value must be an object.";
            if (problem is not null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"sources[{index}].{problem}");
            }
        }

        return null;
    }
}
