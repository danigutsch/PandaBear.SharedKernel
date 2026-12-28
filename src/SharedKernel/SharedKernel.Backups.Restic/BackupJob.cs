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
    /// <param name="cancellationToken">Cancels the read of the exclude files.</param>
    /// <exception cref="InvalidOperationException">An exclude file cannot be used, a pattern is not supported, or a source needs a home directory.</exception>
    public static async Task<IReadOnlyList<BackupJob>> Read(string root, BackupsConfiguration configuration, CancellationToken cancellationToken)
    {
        List<BackupJob> jobs = [];
        foreach (var (index, source) in configuration.Sources.Index())
        {
            var homeMember = string.Create(CultureInfo.InvariantCulture, $"$.sources[{index}].home");
            if (source.Home is null && source.Root[0] == '~')
            {
                throw new InvalidOperationException($"{BackupsConfiguration.RelativePath}: {homeMember} is required, because root starts with ~.");
            }

            var excludes = source.ExcludeFile is null ? [] : await ExcludeFile.Read(root, source.ExcludeFile, source.Home, homeMember, cancellationToken).ConfigureAwait(false);
            jobs.Add(new BackupJob(BackupPlatform.Linux, BackupPlatform.Segments(BackupPlatform.Linux, BackupRules.ResolveHome(source.Root, source.Home!)), excludes));
        }

        if (configuration.WindowsTask is { } task)
        {
            jobs.Add(new BackupJob(
                BackupPlatform.Windows,
                BackupPlatform.Segments(BackupPlatform.Windows, task.Root),
                [.. (task.Excludes ?? []).Select(WindowsPattern)],
                BackupPlatform.Segments(BackupPlatform.Windows, task.CredentialFile)));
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

    private static ExcludePattern WindowsPattern(string exclude, int index) => ExcludePattern.Problem(exclude, BackupPlatform.Windows) is { } problem
        ? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{BackupsConfiguration.RelativePath}: $.windowsTask.excludes[{index}] {problem}"))
        : new ExcludePattern(exclude, BackupPlatform.Windows, null);

    private bool IsCredentialFile(string[] path) => CredentialFile is not null && path.AsSpan().SequenceEqual(CredentialFile);
}
