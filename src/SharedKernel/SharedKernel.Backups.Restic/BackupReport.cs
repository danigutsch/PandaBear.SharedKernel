namespace SharedKernel.Backups.Restic;

/// <summary>The content of <c>reports/last-run.json</c>, which says how the last run of the scheduled backup ended.</summary>
/// <param name="Version">Format version, <c>1</c>.</param>
/// <param name="Result"><c>complete</c>, <c>incomplete</c>, <c>failed</c>, or <c>refused</c>.</param>
/// <param name="ExitCode">The exit code of the worker.</param>
/// <param name="Message">The message of the worker.</param>
/// <param name="Started">When the run started.</param>
/// <param name="Finished">When the run ended.</param>
/// <param name="Snapshot">The snapshot, when restic names one.</param>
/// <param name="Errors">How many errors and diagnostics restic reported.</param>
/// <param name="Kinds">The errors by message, the most frequent first.</param>
/// <param name="Paths">The first paths with an error.</param>
/// <param name="Log">The file with the whole error output of restic, when restic ran the backup.</param>
internal sealed record BackupReport(
    int Version,
    string Result,
    int ExitCode,
    string Message,
    DateTimeOffset Started,
    DateTimeOffset Finished,
    string? Snapshot,
    int Errors,
    IReadOnlyList<BackupReportKind> Kinds,
    IReadOnlyList<string> Paths,
    string? Log);
