using System.Globalization;

namespace SharedKernel.Backups.Restic;

/// <summary>What one declared backup reads and leaves out.</summary>
/// <param name="Platform">The platform.</param>
/// <param name="Root">The directory that is backed up.</param>
/// <param name="Excludes">The patterns of the declaration.</param>
/// <param name="CredentialFiles">The credential file and the files next to it while it is written, which the job always leaves out, or <see langword="null"/>.</param>
internal sealed record BackupJob(string Platform, BackupPath Root, IReadOnlyList<ExcludePattern> Excludes, IReadOnlyList<BackupPath>? CredentialFiles = null)
{
    /// <summary>Returns every declared backup.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="cancellationToken">Cancels the read of the exclude files.</param>
    /// <exception cref="InvalidOperationException">An exclude file cannot be used, a pattern is not supported, a source needs a home directory, or <c>~</c> and an absolute path of the Windows task cannot be compared.</exception>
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
            jobs.Add(new BackupJob(BackupPlatform.Linux, new BackupPath(BackupPlatform.Linux, BackupRules.ResolveHome(source.Root, source.Home!)), excludes));
        }

        if (configuration.WindowsTask is { } task)
        {
            // WHY: The answer must be the same for every caller, so ~ is not resolved. An absolute path can be below the unknown profile folder without a sign of it.
            var isBelowHome = WindowsPath.IsHome(task.Root);
            if (WindowsPath.IsHome(task.CredentialFile) != isBelowHome)
            {
                throw new InvalidOperationException($"{BackupsConfiguration.RelativePath}: $.windowsTask.root and credentialFile cannot be compared, because only one of them starts with ~.");
            }

            jobs.Add(new BackupJob(
                BackupPlatform.Windows,
                new BackupPath(BackupPlatform.Windows, WindowsPath.ResolveHome(task.Root, WindowsPath.AnyHome)),
                [.. (task.Excludes ?? []).Select((exclude, index) => WindowsPattern(exclude, index, isBelowHome))],
                [.. CredentialPaths(WindowsPath.ResolveHome(task.CredentialFile, WindowsPath.AnyHome), task.Vault is not null).Select(static path => new BackupPath(BackupPlatform.Windows, path))]));
        }

        return jobs;
    }

    /// <summary>Reports whether the job leaves out one form of a path.</summary>
    /// <param name="path">The segments of the form.</param>
    public bool Omits(string[] path) =>
        Excludes.Any(pattern => pattern.Matches(path)) || CredentialFiles?.Any(file => path.AsSpan().SequenceEqual(file.Written)) == true;

    /// <summary>Returns what prevents a path from being in the backup, or <see langword="null"/>.</summary>
    /// <param name="path">The path.</param>
    /// <param name="isPrivate">Whether the answer must not say what leaves it out, which would tell a part of the path.</param>
    public string? Obstacle(BackupPath path, bool isPrivate)
    {
        var obstacle = Excludes.FirstOrDefault(pattern => pattern.Hides(path)) is { } pattern ? $"The exclude {pattern.Text} leaves it out of the backup."
            : CredentialFiles?.Any(file => file.CanBeWithin(path) && path.CanBeWithin(file)) == true ? "The backup always leaves out its credential file."
            : null;
        return obstacle is not null && isPrivate ? "An exclude leaves it out of the backup." : obstacle;
    }

    private static IEnumerable<string> CredentialPaths(string credentialFile, bool hasVault) =>
        hasVault ? [credentialFile, .. WindowsCredentialFile.Companions(credentialFile)] : [credentialFile];

    private static ExcludePattern WindowsPattern(string exclude, int index, bool isBelowHome) =>
        (ExcludePattern.Problem(exclude, BackupPlatform.Windows) ?? (isBelowHome && exclude.Contains(':', StringComparison.Ordinal)
            ? "must not start with a drive, because root starts with ~ and the profile folder is not known. Leave out the start of the path."
            : null)) is { } problem
        ? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{BackupsConfiguration.RelativePath}: $.windowsTask.excludes[{index}] {problem}"))
        : new ExcludePattern(exclude, BackupPlatform.Windows, null);
}
