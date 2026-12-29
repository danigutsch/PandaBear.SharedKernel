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
    private const int MaxCombinations = 64;

    private readonly (BackupCatalogEntry Entry, BackupPath Path)[] _entries = Resolve(catalog.Entries, configuration.Sources);

    /// <summary>Returns every problem.</summary>
    public IEnumerable<BackupFinding> Problems() =>
    [
        .. _entries.SelectMany(item => EntryProblems(item.Entry, item.Path).Select(problem => Failed($"{item.Entry.Platform}/{item.Entry.Name}", problem))),
        .. ExclusionProblems(BackupPlatform.Linux),
        .. ExclusionProblems(BackupPlatform.Windows),
        .. ProofProblems(),
    ];

    /// <summary>Returns the entries with their paths.</summary>
    /// <exception cref="InvalidOperationException">A path starts with <c>~</c>, and not every source declares the same home directory.</exception>
    private static (BackupCatalogEntry Entry, BackupPath Path)[] Resolve(IReadOnlyList<BackupCatalogEntry> entries, IReadOnlyList<BackupSourceDeclaration> sources)
    {
        string?[] homes = [.. sources.Select(static source => source.Home).Distinct(StringComparer.Ordinal)];
        return [.. entries.Select((entry, index) => (entry, new BackupPath(entry.Platform, entry.Path[0] == '~' ? BackupRules.ResolveHome(entry.Path, Home(index)) : entry.Path)))];

        // WHY: An entry does not say which source it is for, so a source without a home directory makes ~ ambiguous too.
        string Home(int index) => homes is [{ } home] ? home : throw new InvalidOperationException(string.Create(
            CultureInfo.InvariantCulture,
            $"{BackupCatalog.RelativePath}: $.entries[{index}].path starts with ~, {(homes.Length == 0 || homes.Contains(null) ? $"so {BackupsConfiguration.RelativePath} needs the same home in every source." : "but the sources have different homes. Use an absolute path.")}"));
    }

    private static IReadOnlyList<string[]> Combinations(BackupCatalogEntry entry, BackupPath path) =>
        path.Combinations(MaxCombinations) ?? throw new InvalidOperationException(string.Create(
            CultureInfo.InvariantCulture,
            $"{BackupCatalog.RelativePath}: The path of the {entry.Platform} entry {entry.Name} has more than {MaxCombinations} Unicode forms, because too many of its names have characters with two forms. Use a directory above it."));

    private static BackupFinding Failed(string name, string message) => new(name, BackupVerdict.Failed, message);

    /// <summary>Reports whether two entries cannot both be true: they give one path two sources, or a backup below something left out.</summary>
    private static bool Contradicts((BackupCatalogEntry Entry, BackupPath Path) item, (BackupCatalogEntry Entry, BackupPath Path) other) =>
        item.Entry.Platform == other.Entry.Platform
        && item.Entry.Source != other.Entry.Source
        && item.Path.CanBeWithin(other.Path)
        && (item.Path.Written.Length == other.Path.Written.Length || (item.Entry.Source == BackupCatalogEntry.Backup && other.Entry.Source == BackupCatalogEntry.Excluded));

    private IEnumerable<string> EntryProblems(BackupCatalogEntry entry, BackupPath path)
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

    private string? BackupProblem(BackupCatalogEntry entry, BackupPath path)
    {
        var obstacles = jobs.Where(job => job.Platform == entry.Platform && path.IsWithin(job.Root)).Select(job => job.Obstacle(path)).ToArray();
        return obstacles.Length == 0 ? "No backup of the platform has a root that holds the path."
            : obstacles.Contains(null) ? null
            : obstacles[0];
    }

    private string? ExcludedProblem(BackupCatalogEntry entry, BackupPath path)
    {
        var platformJobs = jobs.Where(job => job.Platform == entry.Platform).ToArray();
        var readers = platformJobs.Where(job => path.CanBeWithin(job.Root) || job.Root.CanBeWithin(path)).ToArray();

        // WHY: Each backup that reads the path, or a part of it from a root below it, must leave it out. A path that no backup
        // reads needs only one matching pattern.
        // The catalog does not show which form the file system has, and each name can have another, so every combination must be left out.
        return !IsOmitted(path.Written) ? "No exclude of the backup matches the path."
            : !Combinations(entry, path).All(IsOmitted) ? "The excludes of the backup do not match the path in every Unicode form. Exclude the composed and the decomposed form of each name."
            : null;

        bool IsOmitted(string[] form) => readers.Length > 0 ? readers.All(job => job.Omits(form)) : platformJobs.Any(job => job.Omits(form));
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
            .SelectMany(static owner => owner.Proofs.SelectMany(static proof => proof.Files), static (owner, path) => (owner.Name, owner.Root, owner.Platform, Path: path))
            .Where(proof => !IsBackedUp(proof.Platform, new BackupPath(proof.Platform, $"{proof.Root.TrimEnd('/', '\\')}/{proof.Path}")))
            .Select(static proof => Failed(proof.Name, $"The proof {proof.Path} is in no backup entry of the platform {proof.Platform}."));
    }

    private bool IsBackedUp(string platform, BackupPath path) =>
        _entries.Any(item => item.Entry is { Source: BackupCatalogEntry.Backup } entry && entry.Platform == platform && path.IsWithin(item.Path));
}
