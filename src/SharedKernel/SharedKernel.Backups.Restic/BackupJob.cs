using System.Globalization;

namespace SharedKernel.Backups.Restic;

/// <summary>What one declared backup reads and leaves out.</summary>
/// <param name="Platform">The platform.</param>
/// <param name="Root">The segments of the directory that is backed up.</param>
/// <param name="Excludes">The patterns of the declaration.</param>
/// <param name="CredentialFile">The segments of the file that the job always leaves out, or <see langword="null"/>.</param>
internal sealed record BackupJob(string Platform, string[] Root, IReadOnlyList<ExcludePattern> Excludes, string[]? CredentialFile = null)
{
    /// <summary>Returns every declared backup.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="home">The home directory.</param>
    /// <param name="cancellationToken">Cancels the read of the exclude files.</param>
    /// <exception cref="InvalidOperationException">An exclude file cannot be used, or a pattern is not supported.</exception>
    /// <exception cref="IOException">An exclude file cannot be read.</exception>
    public static async Task<IReadOnlyList<BackupJob>> Read(string root, BackupsConfiguration configuration, string home, CancellationToken cancellationToken)
    {
        List<BackupJob> jobs = [];
        foreach (var source in configuration.Sources)
        {
            var excludes = source.ExcludeFile is null ? [] : await ExcludeFile.Read(root, source.ExcludeFile, home, cancellationToken).ConfigureAwait(false);
            jobs.Add(new BackupJob(BackupPlatform.Linux, BackupPlatform.Segments(BackupPlatform.Linux, source.Root, home), excludes));
        }

        if (configuration.WindowsTask is { } task)
        {
            jobs.Add(new BackupJob(
                BackupPlatform.Windows,
                BackupPlatform.Segments(BackupPlatform.Windows, task.Root, home),
                [.. (task.Excludes ?? []).Select((exclude, index) => WindowsPattern(exclude, index, home))],
                BackupPlatform.Segments(BackupPlatform.Windows, task.CredentialFile, home)));
        }

        return jobs;
    }

    /// <summary>Reports whether a path is in the directory that is backed up.</summary>
    public bool Contains(string[] path) => BackupPlatform.IsWithin(Root, path);

    /// <summary>Reports whether the job leaves out a path of an excluded entry.</summary>
    public bool Omits(string[] path) => Excludes.Any(pattern => pattern.Matches(path)) || IsCredentialFile(path);

    /// <summary>Returns what prevents a path from being in the backup, or <see langword="null"/>.</summary>
    public string? Obstacle(string[] path) =>
        Excludes.FirstOrDefault(pattern => pattern.Hides(path)) is { } pattern ? $"The exclude {pattern.Text} leaves it out of the backup."
        : IsCredentialFile(path) ? "The backup always leaves out its credential file."
        : null;

    private static ExcludePattern WindowsPattern(string exclude, int index, string home) => ExcludePattern.Problem(exclude, BackupPlatform.Windows) is { } problem
        ? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{BackupsConfiguration.RelativePath}: $.windowsTask.excludes[{index}] {problem}"))
        : new ExcludePattern(exclude, BackupPlatform.Windows, home);

    private bool IsCredentialFile(string[] path) => CredentialFile is not null && path.AsSpan().SequenceEqual(CredentialFile);
}
