using System.Globalization;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Finds where a catalog and the declared backups disagree.</summary>
/// <param name="root">The repository root.</param>
/// <param name="catalog">The catalog.</param>
/// <param name="configuration">The declared backups.</param>
/// <param name="jobs">What the declared backups read and leave out.</param>
internal sealed class CatalogCheck(string root, BackupCatalogDocument catalog, BackupsConfiguration configuration, IReadOnlyList<BackupJob> jobs)
{
    private readonly (BackupCatalogEntry Entry, string[] Path)[] _entries = Resolve(catalog.Entries, configuration.Sources);

    /// <summary>Returns every problem.</summary>
    public IEnumerable<BackupFinding> Problems() =>
    [
        .. _entries.SelectMany(item => EntryProblems(item.Entry, item.Path).Select(problem => Failed($"{item.Entry.Platform}/{item.Entry.Name}", problem))),
        .. ExclusionProblems(BackupPlatform.Linux),
        .. ExclusionProblems(BackupPlatform.Windows),
        .. ProofProblems(),
    ];

    /// <summary>Returns the entries with the segments of their paths.</summary>
    /// <exception cref="InvalidOperationException">A path starts with <c>~</c>, and the sources do not declare exactly one home directory.</exception>
    private static (BackupCatalogEntry Entry, string[] Path)[] Resolve(IReadOnlyList<BackupCatalogEntry> entries, IReadOnlyList<BackupSourceDeclaration> sources)
    {
        string[] homes = [.. sources.Select(static source => source.Home).OfType<string>().Distinct(StringComparer.Ordinal)];
        return [.. entries.Select((entry, index) => (entry, BackupPlatform.Segments(entry.Platform, entry.Path[0] == '~' ? BackupRules.ResolveHome(entry.Path, Home(index)) : entry.Path)))];

        string Home(int index) => homes.Length == 1 ? homes[0] : throw new InvalidOperationException(string.Create(
            CultureInfo.InvariantCulture,
            $"{BackupCatalog.RelativePath}: $.entries[{index}].path starts with ~, {(homes.Length == 0 ? $"so {BackupsConfiguration.RelativePath} needs home in a source." : "but the sources have different homes. Use an absolute path.")}"));
    }

    private static BackupFinding Failed(string name, string message) => new(name, BackupVerdict.Failed, message);

    /// <summary>Reports whether two entries cannot both be true: they give one path two sources, or a backup below something left out.</summary>
    private static bool Contradicts((BackupCatalogEntry Entry, string[] Path) item, (BackupCatalogEntry Entry, string[] Path) other) =>
        item.Entry.Platform == other.Entry.Platform
        && item.Entry.Source != other.Entry.Source
        && BackupPlatform.IsWithin(BackupPlatform.Compose(other.Path), BackupPlatform.Compose(item.Path))
        && (item.Path.Length == other.Path.Length || (item.Entry.Source == BackupCatalogEntry.Backup && other.Entry.Source == BackupCatalogEntry.Excluded));

    private IEnumerable<string> EntryProblems(BackupCatalogEntry entry, string[] path)
    {
        var problem = entry.Source switch
        {
            BackupCatalogEntry.Backup => BackupProblem(entry, path),
            BackupCatalogEntry.Excluded => ExcludedProblem(entry, path),
            _ => DeclarationProblem(entry),
        };
        if (problem is not null)
        {
            yield return problem;
        }

        if (entry is { Source: BackupCatalogEntry.Excluded, Recovery: null })
        {
            yield return "An excluded entry needs recovery.";
        }

        foreach (var (other, _) in _entries.Where(other => Contradicts((entry, path), other)))
        {
            yield return $"The entry {other.Name} has the source {other.Source} for the same path or a directory above it.";
        }
    }

    private string? BackupProblem(BackupCatalogEntry entry, string[] path)
    {
        var obstacles = jobs.Where(job => job.Platform == entry.Platform && job.Contains(path)).Select(job => job.Obstacle(path)).ToArray();
        return obstacles.Length == 0 ? "No backup of the platform has a root that holds the path."
            : obstacles.Contains(null) ? null
            : obstacles[0];
    }

    private string? ExcludedProblem(BackupCatalogEntry entry, string[] path)
    {
        var platformJobs = jobs.Where(job => job.Platform == entry.Platform).ToArray();
        var readers = platformJobs.Where(job => job.Contains(path)).ToArray();

        // WHY: Each backup that reads the path must leave it out. A path that no backup reads needs only one matching pattern.
        var isOmitted = readers.Length > 0 ? readers.All(job => job.Omits(path)) : platformJobs.Any(job => job.Omits(path));
        return isOmitted ? null : "No exclude of the backup matches the path.";
    }

    private string? DeclarationProblem(BackupCatalogEntry entry)
    {
        if (entry.Declaration is null)
        {
            return "A declared entry needs declaration.";
        }

        try
        {
            return File.Exists(RepositoryPath.Parse(entry.Declaration).ResolveUnder(root)) ? null : $"The declaration {entry.Declaration} does not exist.";
        }
        catch (InvalidOperationException)
        {
            return $"The declaration {entry.Declaration} is reached through a link.";
        }
    }

    private IEnumerable<BackupFinding> ExclusionProblems(string platform)
    {
        var listed = (catalog.Exclusions ?? []).Where(exclusion => exclusion.Platform == platform).Select(static exclusion => exclusion.Pattern).ToArray();
        var used = jobs.Where(job => job.Platform == platform).SelectMany(static job => job.Excludes).Select(static exclude => exclude.Text).ToArray();
        return
        [
            .. used.Except(listed, StringComparer.Ordinal).Select(pattern => Failed(platform, $"The backup leaves out {pattern}, which the exclusions do not list.")),
            .. listed.Except(used, StringComparer.Ordinal).Select(pattern => Failed(platform, $"The exclusions list {pattern}, which no backup leaves out.")),
        ];
    }

    private IEnumerable<BackupFinding> ProofProblems()
    {
        // WHY: The jobs were read first, which refuses a root below ~ without a declared home.
        var sources = configuration.Sources.Select(static source => (source.Name, Root: BackupRules.ResolveHome(source.Root, source.Home!), Platform: BackupPlatform.Linux, Proofs: source.Proofs ?? []));
        var machines = (configuration.Fleet?.Proofs ?? []).Select(static machine => (Name: machine.Machine, machine.Root, Platform: BackupPlatform.Of(machine.Root), machine.Proofs));
        return sources.Concat(machines)
            .SelectMany(static owner => owner.Proofs, static (owner, proof) => (owner.Name, owner.Root, owner.Platform, proof.Path))
            .Where(proof => !IsBackedUp(proof.Platform, BackupPlatform.Segments(proof.Platform, $"{proof.Root.TrimEnd('/', '\\')}/{proof.Path}")))
            .Select(static proof => Failed(proof.Name, $"The proof {proof.Path} is in no backup entry of the platform {proof.Platform}."));
    }

    private bool IsBackedUp(string platform, string[] path) =>
        _entries.Any(item => item.Entry is { Source: BackupCatalogEntry.Backup } entry && entry.Platform == platform && BackupPlatform.IsWithin(item.Path, path));
}
