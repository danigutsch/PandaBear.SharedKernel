using System.Globalization;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Finds where a catalog, its private inventory, and the declared backups disagree.</summary>
/// <param name="root">The repository root.</param>
/// <param name="catalog">The catalog.</param>
/// <param name="inventory">The private inventory, or <see langword="null"/>. A finding has only positions of it.</param>
/// <param name="names">The names and packages of both.</param>
/// <param name="configuration">The declared backups.</param>
/// <param name="jobs">What the declared backups read and leave out.</param>
internal sealed class CatalogCheck(
    string root, BackupCatalogDocument catalog, CatalogInventoryDocument? inventory, CatalogNames names, BackupsConfiguration configuration, IReadOnlyList<BackupJob> jobs)
{
    private const int MaxCombinations = 64;

    private readonly CatalogItem[] _items = Resolve([.. Items(catalog.Entries, isPrivate: false), .. Items(inventory?.Entries ?? [], isPrivate: true)], configuration);

    /// <summary>Returns every problem.</summary>
    public IEnumerable<BackupFinding> Problems() =>
    [
        .. _items.SelectMany(item => EntryProblems(item).Select(problem => Failed(item.Name, problem))),
        .. ExclusionProblems(BackupPlatform.Linux),
        .. ExclusionProblems(BackupPlatform.Windows),
        .. ProofProblems(),
        .. InstalledProblems(),
        .. SeedingProblems(),
        .. FactorProblems(),
    ];

    /// <summary>Returns the entries with their positions.</summary>
    public static IEnumerable<CatalogItem> Items(IReadOnlyList<BackupCatalogEntry> entries, bool isPrivate) =>
        entries.Select((entry, index) => new CatalogItem(entry, index, isPrivate));

    /// <summary>Returns the entries with their paths.</summary>
    /// <exception cref="InvalidOperationException">
    /// A path starts with <c>~</c>, and not every source declares the same home directory or the root of the Windows task is absolute, or a private path cannot be compared.
    /// </exception>
    private static CatalogItem[] Resolve(IReadOnlyList<CatalogItem> items, BackupsConfiguration configuration)
    {
        string?[] homes = [.. configuration.Sources.Select(static source => source.Home).Distinct(StringComparer.Ordinal)];
        return [.. items.Select(item => item.Entry.Platform == BackupPlatform.Android ? item : item with { Path = PathOf(item) })];

        BackupPath PathOf(CatalogItem item)
        {
            // WHY: The ~ of a Mac is the home directory of another machine, so it is compared as it is written.
            var path = item.Entry.Path[0] != '~' ? item.Entry.Path : item.JobPlatform switch
            {
                BackupPlatform.Linux => BackupRules.ResolveHome(item.Entry.Path, Home(item)),
                BackupPlatform.Windows => WindowsPath.ResolveHome(item.Entry.Path, WindowsHome(item)),
                _ => item.Entry.Path,
            };
            try
            {
                return new BackupPath(item.Entry.Platform, path);
            }
            catch (InvalidOperationException) when (item.IsPrivate)
            {
                throw new InvalidOperationException($"{item.Location}.path has characters that cannot be compared as restic does.");
            }
        }

        // WHY: With an absolute root, an exclude can name the profile folder, and nothing would show that it leaves out the entry.
        string WindowsHome(CatalogItem item) => configuration.WindowsTask is { } task && WindowsPath.IsHome(task.Root) ? WindowsPath.AnyHome : throw new InvalidOperationException(
            $"{item.Location}.path starts with ~, so {BackupsConfiguration.RelativePath} needs a windowsTask.root that starts with ~ too.");

        // WHY: An entry does not say which source it is for, so a source without a home directory makes ~ ambiguous too.
        string Home(CatalogItem item) => homes is [{ } home] ? home : throw new InvalidOperationException(
            $"{item.Location}.path starts with ~, {(homes.Length == 0 || homes.Contains(null) ? $"so {BackupsConfiguration.RelativePath} needs the same home in every source." : "but the sources have different homes. Use an absolute path.")}");
    }

    private static IReadOnlyList<string[]> Combinations(CatalogItem item) =>
        item.Path!.Combinations(MaxCombinations) ?? throw new InvalidOperationException(string.Create(
            CultureInfo.InvariantCulture,
            $"{item.Location}.path has more than {MaxCombinations} Unicode forms, because too many of its names have characters with two forms. Use a directory above it."));

    private static BackupFinding Failed(string name, string message) => new(name, BackupVerdict.Failed, message);

    private static BackupFinding InventoryProblem(string section, int index, string message) =>
        Failed(string.Create(CultureInfo.InvariantCulture, $"{BackupCatalog.InventoryName} {section}[{index}]"), message);

    /// <summary>Reports whether two entries cannot both be true: they give one path two sources, or a backup below something left out.</summary>
    private static bool Contradicts(CatalogItem item, CatalogItem other) =>
        item.Entry.Platform == other.Entry.Platform
        && item.Entry.Source != other.Entry.Source
        && item.Path is { } path
        && other.Path is { } above
        && path.CanBeWithin(above)
        && (path.Written.Length == above.Written.Length || (item.Entry.Source == BackupCatalogEntry.Backup && other.Entry.Source == BackupCatalogEntry.Excluded));

    private IEnumerable<string> EntryProblems(CatalogItem item)
    {
        var problem = item.Entry.Source switch
        {
            BackupCatalogEntry.Backup => BackupProblem(item, item.Path!),
            BackupCatalogEntry.Excluded => item.JobPlatform is null ? null : ExcludedProblem(item, item.Path!),
            _ => DeclarationProblem(item),
        };
        if (problem is not null)
        {
            yield return problem;
        }

        if (item.Entry is { Source: BackupCatalogEntry.Excluded, Recovery: null })
        {
            yield return "An excluded entry needs recovery.";
        }

        // WHY: A finding about the public entry of a pair would tell which path the private one has, so only the private entry has a finding.
        foreach (var contradiction in _items
            .Where(other => item.IsPrivate ? Contradicts(item, other) || Contradicts(other, item) : !other.IsPrivate && Contradicts(item, other))
            .Select(other => item.IsPrivate
                ? "The entry contradicts another entry."
                : $"The entry {other.Entry.Name} has the source {other.Entry.Source} for the same path or a directory above it.")
            .Distinct())
        {
            yield return contradiction;
        }

        foreach (var platform in BackupPlatform.All.Where(platform => NeedsReason(item.Entry, platform)))
        {
            yield return $"A package manager of the entry also reaches {platform}. The name needs an entry for it, or a reason in absentOn.";
        }
    }

    /// <summary>Reports whether a package manager of an entry reaches a platform for which nothing says what becomes of the settings.</summary>
    private bool NeedsReason(BackupCatalogEntry entry, string platform) =>
        platform != BackupPlatform.Wsl
        && entry.Packages?.Keys.Any(manager => PackageManagers.SharesSettings(manager) && PackageManagers.Reaches(manager, platform)) == true
        && !names.IsExplained(platform, entry.Name);

    private string? BackupProblem(CatalogItem item, BackupPath path)
    {
        var obstacles = jobs.Where(job => job.Platform == item.JobPlatform && path.IsWithin(job.Root)).Select(job => job.Obstacle(path, item.IsPrivate)).ToArray();
        return obstacles.Length == 0 ? "No backup of the platform has a root that holds the path."
            : obstacles.Contains(null) ? null
            : obstacles[0];
    }

    private string? ExcludedProblem(CatalogItem item, BackupPath path)
    {
        var platformJobs = jobs.Where(job => job.Platform == item.JobPlatform).ToArray();
        var readers = platformJobs.Where(job => path.CanBeWithin(job.Root) || job.Root.CanBeWithin(path)).ToArray();

        // WHY: Each backup that reads the path, or a part of it from a root below it, must leave it out. A path that no backup
        // reads needs only one matching pattern.
        // The catalog does not show which form the file system has, and each name can have another, so every combination must be left out.
        return !IsOmitted(path.Written) ? "No exclude of the backup matches the path."
            : !Combinations(item).All(IsOmitted) ? "The excludes of the backup do not match the path in every Unicode form. Exclude the composed and the decomposed form of each name."
            : null;

        bool IsOmitted(string[] form) => readers.Length > 0 ? readers.All(job => job.Omits(form)) : platformJobs.Any(job => job.Omits(form));
    }

    private string? DeclarationProblem(CatalogItem item)
    {
        if (item.Entry.Declaration is not { } declaration)
        {
            return "A declared entry needs declaration.";
        }

        var name = item.IsPrivate ? "The declaration" : $"The declaration {declaration}";
        try
        {
            return File.Exists(RepositoryPath.Parse(declaration).ResolveUnder(root)) ? null : $"{name} does not exist.";
        }
        catch (InvalidOperationException)
        {
            return $"{name} is reached through a link.";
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

    /// <summary>Returns the installed packages that belong to no name.</summary>
    private IEnumerable<BackupFinding> InstalledProblems() =>
        from manager in (inventory?.Installed ?? new Dictionary<string, IReadOnlyList<string>>()).OrderBy(static pair => pair.Key, StringComparer.Ordinal)
        from id in manager.Value.Index()
        where names.OwnerOf(manager.Key, id.Item) is null
        select InventoryProblem($"installed.{manager.Key}", id.Index, "No entry of the catalog or the inventory has it in packages.");

    /// <summary>Returns the installed Android apps without a row in <c>seeding</c>, and the rows without an Android app.</summary>
    private IEnumerable<BackupFinding> SeedingProblems()
    {
        if (inventory?.Seeding is not { } seeding)
        {
            return [];
        }

        var seeded = seeding.Select(static row => row.Name).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. (inventory.Installed?.GetValueOrDefault(BackupPlatform.Android) ?? []).Index()
                .Where(id => names.OwnerOf(BackupPlatform.Android, id.Item) is { } name && !seeded.Contains(name))
                .Select(static id => InventoryProblem($"installed.{BackupPlatform.Android}", id.Index, "The name that has it in packages has no row in seeding.")),
            .. seeding.Index()
                .Where(row => !names.HasPackage(BackupPlatform.Android, row.Item.Name))
                .Select(static row => InventoryProblem("seeding", row.Index, "No entry with this name has an android package.")),
        ];
    }

    /// <summary>Returns the applications that open the vault and have no recovery, or one that needs the vault.</summary>
    private IEnumerable<BackupFinding> FactorProblems()
    {
        foreach (var (index, factor) in (inventory?.Factors ?? []).Index())
        {
            // WHY: The reader can be on any of the platforms, so one good text does not make up for another that leads to the vault.
            var recoveries = _items.Where(item => item.Entry.Name == factor).Select(static item => item.Entry.Recovery).OfType<string>().ToArray();
            if (recoveries.Length == 0)
            {
                yield return InventoryProblem("factors", index, "No entry with this name has recovery.");
            }
            else if (recoveries.Any(recovery => inventory!.NeedsVault(recovery)))
            {
                yield return InventoryProblem("factors", index, "A recovery of an entry with this name needs the vault.");
            }
        }
    }

    private bool IsBackedUp(string platform, BackupPath path) =>
        _items.Any(item => item.Entry.Source == BackupCatalogEntry.Backup && item.JobPlatform == platform && path.IsWithin(item.Path!));
}
