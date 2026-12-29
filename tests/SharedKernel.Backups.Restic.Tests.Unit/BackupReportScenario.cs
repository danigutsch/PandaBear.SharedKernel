namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A temporary directory with at most one backup report, and a fixed clock that its age is measured with.</summary>
internal sealed class BackupReportScenario : IDisposable
{
    /// <summary>The time of the clock.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _directory = new();

    /// <summary>Gets the path of the report.</summary>
    public string ReportPath => Path.Join(_directory.Path, "last-run.json");

    /// <summary>Writes the report.</summary>
    public void Write(string content) => File.WriteAllText(ReportPath, content);

    /// <summary>Checks a report that may be three days old, by default the one of this scenario.</summary>
    public async Task<string?> Check(string? path = null) =>
        await BackupReportCheck.Run(path ?? ReportPath, 3, new FixedTimeProvider(Now), TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
