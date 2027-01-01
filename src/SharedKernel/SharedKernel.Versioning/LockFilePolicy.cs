using System.IO.Enumeration;
using System.Text.Json;
using System.Xml.Linq;
using SharedKernel.IO;
using SharedKernel.Repositories;

namespace SharedKernel.Versioning;

/// <summary>
/// Verifies the lock file policy of a repository: a project may drop its <c>packages.lock.json</c> only when it is listed in
/// <c>lockExemptProjects</c> of <c>.config/sharedkernel-repo.json</c> and opts out in its project file; every other project
/// keeps its lock file; what an exempt project resolves is locked elsewhere; a retained library locks a package that no other
/// lock file covers, within <c>lockRetentionScope</c> when it is set; and the closure of each <c>lockRuntimeIdentifiers</c> project locks its runtime identifiers.
/// </summary>
public static class LockFilePolicy
{
    private const string LockFileName = "packages.lock.json";

    /// <summary>
    /// Scans every project file under <paramref name="repositoryRoot"/>, outside <c>bin</c>, <c>obj</c>, <c>.git</c>,
    /// <c>.local</c>, <c>.worktrees</c>, <c>artifacts</c> and <c>node_modules</c>, against the policy of the repository configuration.
    /// </summary>
    /// <remarks>
    /// It reports, in this order: a <c>lockExemptProjects</c> entry that names no project file or breaks the ordinal order;
    /// per project in path order, an exempt project that keeps a lock file or does not set <c>RestorePackagesWithLockFile</c>
    /// to false unconditionally, and a locked project that has no lock file or opts out; the package versions that the restored
    /// assets of an exempt project resolve and no lock file locks, or the missing restore; each retained library, meaning a
    /// project in <c>lockRetentionScope</c>, or any project when it is unset, that is not an application, worker, test or other
    /// executable, whose packages every other lock file covers; and
    /// each project of a <c>lockRuntimeIdentifiers</c> closure whose lock file has no target for a runtime identifier.
    /// Restore assets are read beside the project or from <c>.build/obj/&lt;project name&gt;</c>.
    /// </remarks>
    /// <param name="repositoryRoot">The repository root.</param>
    /// <returns>The projects checked and the findings.</returns>
    /// <exception cref="ArgumentException"><paramref name="repositoryRoot"/> is <see langword="null"/>, empty, white space or not a directory.</exception>
    /// <exception cref="InvalidOperationException">The repository configuration is invalid.</exception>
    public static LockFilePolicyReport Verify(string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        var root = Path.GetFullPath(repositoryRoot);
        if (!Directory.Exists(root))
        {
            throw new ArgumentException($"Repository root does not exist: {repositoryRoot}");
        }

        var policy = ReadPolicy(root);
        var projects = PackageLockInventory.EnumerateMaintainedFiles(root, PackageLockInventory.IsProjectFileName)
            .Select(path => Relative(root, path))
            .Order(StringComparer.Ordinal)
            .ToArray();
        var exempt = policy.ExemptProjects.ToHashSet(StringComparer.Ordinal);
        List<string> issues = [];
        CheckExemptList(policy.ExemptProjects, projects, issues);
        foreach (var project in projects)
        {
            CheckProject(root, project, exempt.Contains(project), issues);
        }

        var locked = projects.Where(project => HasLock(root, project)).ToArray();
        var pairs = locked.ToDictionary(project => project, project => ReadLockedPairs(root, project), StringComparer.Ordinal);
        var allLocked = pairs.Values.SelectMany(static set => set).ToHashSet(StringComparer.OrdinalIgnoreCase);
        CheckExemptCoverage(root, projects.Where(exempt.Contains), allLocked, issues);
        CheckRedundantLibraries(root, locked.Where(project => !exempt.Contains(project) && InScope(policy.RetentionScope, project)), pairs, issues);
        CheckRuntimeIdentifiers(root, policy.RuntimeIdentifiers, issues);
        return new LockFilePolicyReport(projects.Length, projects.Count(exempt.Contains), issues);
    }

    /// <summary>Returns why an exempt project breaks the policy, or <see langword="null"/> when it follows it.</summary>
    internal static string? FindExemptionError(XDocument project, bool hasLockFile)
    {
        var declarations = project.Root?.Elements("PropertyGroup")
            .SelectMany(static group => group.Elements("RestorePackagesWithLockFile")).ToArray();
        if (declarations is not [var setting]
            || setting.Parent?.Attribute("Condition") is not null
            || setting.Attribute("Condition") is not null
            || !string.Equals(setting.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase))
        {
            return "is listed in lockExemptProjects and must set RestorePackagesWithLockFile to false unconditionally in its project file.";
        }

        return hasLockFile ? "is listed in lockExemptProjects and must not keep a packages.lock.json." : null;
    }

    private static LockPolicyConfiguration ReadPolicy(string root)
    {
        var path = Path.Combine(root, ".config", "sharedkernel-repo.json");
        if (!File.Exists(path))
        {
            return new LockPolicyConfiguration([], [], []);
        }

        return ConsumerConfigurationFile.ParseLockPolicy(BoundedReader.ReadAllBytes(path, BoundedReader.TextFileLimit));
    }

    private static void CheckExemptList(IReadOnlyList<string> exempt, string[] projects, List<string> issues)
    {
        var known = projects.ToHashSet(StringComparer.Ordinal);
        foreach (var project in exempt.Where(project => !known.Contains(project)))
        {
            issues.Add($"{project}: is listed in lockExemptProjects but is not a project file of the repository.");
        }

        if (!exempt.SequenceEqual(exempt.Order(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            issues.Add(".config/sharedkernel-repo.json: lockExemptProjects must be sorted in ordinal order.");
        }
    }

    private static void CheckProject(string root, string project, bool isExempt, List<string> issues)
    {
        var hasLock = HasLock(root, project);
        var document = XDocument.Load(Path.Combine(root, project));
        if (isExempt)
        {
            if (FindExemptionError(document, hasLock) is { } error)
            {
                issues.Add($"{project}: {error}");
            }

            return;
        }

        if (!hasLock)
        {
            issues.Add($"{project}: has no packages.lock.json. Restore it, or list the project in lockExemptProjects when every package it resolves is locked by another project.");
        }

        if (document.Descendants("RestorePackagesWithLockFile").Any(static setting => string.Equals(setting.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase)))
        {
            issues.Add($"{project}: sets RestorePackagesWithLockFile to false but is not listed in lockExemptProjects.");
        }
    }

    private static void CheckExemptCoverage(string root, IEnumerable<string> exempt, HashSet<string> allLocked, List<string> issues)
    {
        foreach (var project in exempt)
        {
            var assets = FindRestoreAssets(root, project);
            if (assets is null)
            {
                issues.Add($"{project}: is listed in lockExemptProjects and has no restored project.assets.json; run dotnet restore for the solution before verifying.");
                continue;
            }

            foreach (var package in ReadAssetsPairs(assets).Where(package => !allLocked.Contains(package)).Order(StringComparer.OrdinalIgnoreCase))
            {
                issues.Add($"{project}: resolves {package}, which no committed lock file locks, so the dependency snapshot would omit it. Remove the project from lockExemptProjects and its RestorePackagesWithLockFile=false, then restore to create its packages.lock.json.");
            }
        }
    }

    private static bool InScope(IReadOnlyList<string> scope, string project) =>
        scope.Count == 0 || scope.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, project, ignoreCase: false));

    private static void CheckRedundantLibraries(string root, IEnumerable<string> retained, Dictionary<string, HashSet<string>> pairs, List<string> issues)
    {
        foreach (var project in retained.Where(project => !IsExecutable(root, project)))
        {
            var others = pairs.Where(other => !string.Equals(other.Key, project, StringComparison.Ordinal)).SelectMany(static other => other.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (pairs[project].All(others.Contains))
            {
                issues.Add($"{project}: its lock file adds nothing, because every other lock file covers its packages. List it in lockExemptProjects, set RestorePackagesWithLockFile to false and delete the lock; remove one library at a time in sorted order and verify again.");
            }
        }
    }

    private static void CheckRuntimeIdentifiers(string root, IReadOnlyList<LockRuntimeIdentifierRule> rules, List<string> issues)
    {
        foreach (var (rootProject, identifiers) in rules)
        {
            if (!File.Exists(Path.Combine(root, rootProject)))
            {
                issues.Add($"{rootProject}: is listed in lockRuntimeIdentifiers but is not a project file of the repository.");
                continue;
            }

            foreach (var project in ReadClosure(root, rootProject).Where(project => HasLock(root, project)))
            {
                var targets = ReadLockTargets(root, project);
                foreach (var identifier in identifiers.Where(identifier => !targets.Any(target => target.EndsWith("/" + identifier, StringComparison.Ordinal))))
                {
                    issues.Add($"{project}: its lock file has no target for {identifier}, which the closure of {rootProject} restores in locked mode. Set RuntimeIdentifiers to {identifier} and restore with --force-evaluate.");
                }
            }
        }
    }

    private static string[] ReadClosure(string root, string rootProject)
    {
        HashSet<string> closure = new(StringComparer.Ordinal) { rootProject };
        Queue<string> pending = new([rootProject]);
        while (pending.TryDequeue(out var current))
        {
            var directory = Path.GetDirectoryName(Path.Combine(root, current))!;
            foreach (var include in XDocument.Load(Path.Combine(root, current)).Descendants("ProjectReference").Select(static reference => (string?)reference.Attribute("Include")).OfType<string>())
            {
                var reference = Relative(root, Path.GetFullPath(Path.Combine(directory, include.Replace('\\', '/'))));
                if (File.Exists(Path.Combine(root, reference)) && closure.Add(reference))
                {
                    pending.Enqueue(reference);
                }
            }
        }

        return [.. closure.Order(StringComparer.Ordinal)];
    }

    private static bool IsExecutable(string root, string project)
    {
        var document = XDocument.Load(Path.Combine(root, project));
        var sdk = document.Root?.Attribute("Sdk")?.Value ?? string.Empty;
        var outputType = document.Descendants("OutputType").LastOrDefault()?.Value;
        var isTestProject = string.Equals(document.Descendants("IsTestProject").LastOrDefault()?.Value, "true", StringComparison.OrdinalIgnoreCase);
        var referencesRunner = document.Descendants("PackageReference")
            .Any(static reference => reference.Attribute("Include")?.Value.StartsWith("xunit.v3", StringComparison.OrdinalIgnoreCase) == true);
        return sdk is not "Microsoft.NET.Sdk" and not "Microsoft.NET.Sdk.Razor"
            || outputType is "Exe" or "WinExe"
            || isTestProject
            || referencesRunner;
    }

    private static bool HasLock(string root, string project) =>
        File.Exists(Path.Combine(root, Path.GetDirectoryName(project)!, LockFileName));

    private static string? FindRestoreAssets(string root, string project)
    {
        string[] candidates =
        [
            Path.Combine(root, Path.GetDirectoryName(project)!, "obj", "project.assets.json"),
            Path.Combine(root, ".build", "obj", Path.GetFileNameWithoutExtension(project), "project.assets.json"),
        ];
        return Array.Find(candidates, File.Exists);
    }

    private static HashSet<string> ReadLockedPairs(string root, string project)
    {
        HashSet<string> pairs = new(StringComparer.OrdinalIgnoreCase);
        using var document = ReadJson(Path.Combine(root, Path.GetDirectoryName(project)!, LockFileName));
        foreach (var framework in document.RootElement.GetProperty("dependencies").EnumerateObject())
        {
            foreach (var package in framework.Value.EnumerateObject())
            {
                if (package.Value.TryGetProperty("resolved", out var resolved)
                    && !(package.Value.TryGetProperty("type", out var type) && type.GetString() == "Project"))
                {
                    pairs.Add(package.Name + "@" + resolved.GetString());
                }
            }
        }

        return pairs;
    }

    private static string[] ReadLockTargets(string root, string project)
    {
        using var document = ReadJson(Path.Combine(root, Path.GetDirectoryName(project)!, LockFileName));
        return [.. document.RootElement.GetProperty("dependencies").EnumerateObject().Select(static target => target.Name)];
    }

    private static HashSet<string> ReadAssetsPairs(string assets)
    {
        HashSet<string> pairs = new(StringComparer.OrdinalIgnoreCase);
        using var document = ReadJson(assets);
        foreach (var target in document.RootElement.GetProperty("targets").EnumerateObject())
        {
            foreach (var library in target.Value.EnumerateObject())
            {
                if (library.Value.TryGetProperty("type", out var type) && type.GetString() == "package")
                {
                    var separator = library.Name.LastIndexOf('/', StringComparison.Ordinal);
                    pairs.Add(library.Name[..separator] + "@" + library.Name[(separator + 1)..]);
                }
            }
        }

        return pairs;
    }

    private static JsonDocument ReadJson(string path)
    {
        try
        {
            return JsonDocument.Parse(BoundedReader.ReadAllBytes(path, BoundedReader.TextFileLimit));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException)
        {
            throw new ArgumentException($"Invalid JSON file: {path}", exception);
        }
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
