using System.Globalization;
using System.IO.Enumeration;

namespace SharedKernel.CI;

/// <summary>
/// Selects the test projects and non-test projects that a change affects, and selects every test project when the
/// change cannot be bounded.
/// </summary>
public static class ProjectSelector
{
    /// <summary>The <see cref="SelectedTest.SelectedBy"/> entry of a test project that the configuration always selects.</summary>
    public const string AlwaysSelected = "alwaysSelected";

    /// <summary>Checks the configured project lists against the solution.</summary>
    /// <exception cref="InvalidOperationException">
    /// A slice or <c>alwaysSelected</c> entry is not a test project of the solution, a quality build entry is not a solution
    /// project, a slice's service is not a solution project or is a test project, or a test has no slice or default slice.
    /// </exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Validate(CiConfiguration configuration, SolutionGraph graph)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(graph);
        var known = graph.Projects.ToHashSet(StringComparer.Ordinal);
        foreach (var project in configuration.QualityBuild?.Projects ?? [])
        {
            if (!known.Contains(project))
            {
                throw CiConfigurationFile.Invalid("$.qualityBuild.projects names " + project + ", which is not a project of " + graph.Solution + ".");
            }
        }

        for (var index = 0; index < configuration.Selection.AlwaysSelected.Count; index++)
        {
            ValidateTestProject(configuration.Selection.AlwaysSelected[index], "$.selection.alwaysSelected[" + Index(index) + "]", known, graph);
        }

        var rules = configuration.Selection.TestPaths ?? [];
        for (var rule = 0; rule < rules.Count; rule++)
        {
            for (var index = 0; index < rules[rule].Tests.Count; index++)
            {
                ValidateTestProject(rules[rule].Tests[index], "$.selection.testPaths[" + Index(rule) + "].tests[" + Index(index) + "]", known, graph);
            }
        }

        for (var slice = 0; slice < configuration.Slices.Count; slice++)
        {
            var projects = configuration.Slices[slice].Projects;
            for (var index = 0; index < projects.Count; index++)
            {
                ValidateTestProject(projects[index], "$.slices[" + Index(slice) + "].projects[" + Index(index) + "]", known, graph);
            }

            if (configuration.Slices[slice].Service is { } service)
            {
                ValidateServiceProject(service.Project, "$.slices[" + Index(slice) + "].service.project", known, graph);
            }
        }

        if (configuration.DefaultSlice is null)
        {
            var sliced = Owned(configuration);
            var unsliced = graph.Tests.Where(test => !sliced.Contains(test)).Order(StringComparer.Ordinal).ToArray();
            if (unsliced.Length > 0)
            {
                throw CiConfigurationFile.Invalid(
                    "$.slices must list every test project of " + graph.Solution + " when $.defaultSlice is not set. Unlisted: " + string.Join(", ", unsliced) + ".");
            }
        }
    }

    /// <summary>Selects the projects for a change.</summary>
    /// <param name="configuration">The validated configuration.</param>
    /// <param name="graph">The solution.</param>
    /// <param name="changes">The changed paths, or <see langword="null"/> to select every test project.</param>
    /// <param name="fullReason">Why <paramref name="changes"/> is <see langword="null"/>.</param>
    /// <param name="nonInertBuildFile">Why a tracked build file is not inert, or <see langword="null"/> when every one is.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static SelectionPlan Select(
        CiConfiguration configuration, SolutionGraph graph, IReadOnlyList<string>? changes, string? fullReason, string? nonInertBuildFile) =>
        Select(configuration, graph, changes, fullReason, nonInertBuildFile, new HashSet<string>(StringComparer.Ordinal));

    /// <summary>
    /// Selects the projects for a change, reading each changed package version file of the repository at <paramref name="root"/>
    /// at the base revision through <paramref name="show"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> or <paramref name="graph"/> is <see langword="null"/>.</exception>
    internal static async Task<SelectionPlan> Select(
        CiConfiguration configuration,
        SolutionGraph graph,
        IReadOnlyList<string>? changes,
        string? fullReason,
        string? nonInertBuildFile,
        string root,
        Func<string, Task<string>> show)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(graph);
        var packageVersionFiles = await PackageVersionFile.ChangedOnlyInPackages(root, graph.Tests, changes, show).ConfigureAwait(false);
        return Select(configuration, graph, changes, fullReason, nonInertBuildFile, packageVersionFiles);
    }

    /// <summary>
    /// Selects the projects for a change in which each of <paramref name="packageVersionFiles"/> differs from the base only in its
    /// package versions: such a path builds every project and selects no test project, as the changed lock files select them.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> or <paramref name="graph"/> is <see langword="null"/>.</exception>
    private static SelectionPlan Select(
        CiConfiguration configuration,
        SolutionGraph graph,
        IReadOnlyList<string>? changes,
        string? fullReason,
        string? nonInertBuildFile,
        IReadOnlySet<string> packageVersionFiles)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(graph);
        if (changes is null)
        {
            return Full(configuration, graph, fullReason ?? "Every test project is selected.");
        }

        if (changes.Count == 0)
        {
            return Plan(configuration, false, true, ["No path changed between the base and HEAD."], [], []);
        }

        var reasons = new List<string>();
        var owners = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var mapped = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var mappedBuildOwners = new HashSet<string>(StringComparer.Ordinal);
        string[] versionsOnly = [.. changes.Where(packageVersionFiles.Contains).Distinct(StringComparer.Ordinal)];
        reasons.AddRange(versionsOnly.Select(static path => path + ": only package versions changed, so every project is built and the changed lock files select the tests."));
        var classification = new PathClassification(reasons, owners, mapped, mappedBuildOwners) { FullBuild = versionsOnly.Length > 0 };
        foreach (var path in changes.Except(versionsOnly, StringComparer.Ordinal))
        {
            if (Classify(configuration, graph, path, nonInertBuildFile, classification) is { } reason)
            {
                return Full(configuration, graph, reason);
            }
        }

        if (owners.Count == 0 && mapped.Count == 0)
        {
            return Plan(configuration, false, !classification.FullBuild, [.. reasons], classification.Build(graph, []), []);
        }

        var changed = owners.Values.SelectMany(static projects => projects).ToHashSet(StringComparer.Ordinal);
        var affected = graph.WithDependents(changed);
        var always = configuration.Selection.AlwaysSelected.ToHashSet(StringComparer.Ordinal);
        var tests = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var test in affected.Where(graph.Tests.Contains).Concat(always).Concat(mapped.Values.SelectMany(static projects => projects)).Distinct(StringComparer.Ordinal))
        {
            var closure = graph.Closure(test);
            string[] selectedBy =
            [
                .. owners.Where(owner => owner.Value.Any(closure.Contains)).Select(static owner => owner.Key),
                .. mapped.Where(path => path.Value.Contains(test, StringComparer.Ordinal)).Select(static path => path.Key),
            ];
            tests[test] = always.Contains(test) ? [.. selectedBy, AlwaysSelected] : selectedBy;
        }

        if (configuration.Selection.RequireCoveringTests)
        {
            var closures = tests.Keys.Select(graph.Closure).ToArray();
            var uncovered = changed.Order(StringComparer.Ordinal).FirstOrDefault(project => !closures.Any(closure => closure.Contains(project)));
            if (uncovered is not null)
            {
                return Full(configuration, graph, uncovered + ": changed, and no selected test project depends on it.");
            }
        }

        foreach (var project in affected.Except(changed).Order(StringComparer.Ordinal))
        {
            reasons.Add(project + ": depends on a changed project.");
        }

        var affectedBuild = mappedBuildOwners.Count == 0 ? affected : graph.WithDependents(changed.Concat(mappedBuildOwners));
        string[] build = [.. affectedBuild.Where(project => !graph.Tests.Contains(project)).Order(StringComparer.Ordinal)];
        return Plan(configuration, false, false, [.. reasons], classification.Build(graph, build), tests);
    }

    /// <summary>
    /// Records why <paramref name="path"/> selects what it selects, or returns why it selects every test project.
    /// </summary>
    private static string? Classify(
        CiConfiguration configuration, SolutionGraph graph, string path, string? nonInertBuildFile, PathClassification classification)
    {
        if (Match(configuration.Selection.FullValidation, path) is { } pattern)
        {
            return path + ": matches the full-validation pattern " + pattern + ".";
        }

        var fullBuild = Match(configuration.Selection.FullBuild ?? [], path);
        if (fullBuild is not null)
        {
            classification.FullBuild = true;
            classification.Reasons.Add(path + ": matches the full-build pattern " + fullBuild + ", so every project is built.");
        }

        // WHY: A documentation path that a project includes is classified as any other path, so it selects its owners.
        var documentation = Match(configuration.Selection.Documentation, path);
        var testPath = (configuration.Selection.TestPaths ?? []).FirstOrDefault(rule => Match(rule.Paths, path) is not null);
        if (documentation is not null && nonInertBuildFile is null && !graph.Includes(path))
        {
            if (graph.Uncertainty is { } documentationUncertainty)
            {
                return path + ": matches the documentation pattern " + documentation + ", but " + documentationUncertainty;
            }

            classification.Reasons.Add(path + ": matches the documentation pattern " + documentation + ".");
            if (testPath is not null)
            {
                // WHY: A documentation file builds nothing, but a test path still names the tests that read it.
                classification.Mapped[path] = testPath.Tests;
                classification.Reasons.Add(path + ": selects " + string.Join(", ", testPath.Tests) + " through $.selection.testPaths.");
            }

            return null;
        }

        if (graph.Uncertainty is { } uncertainty)
        {
            return path + ": changed, and " + uncertainty;
        }

        var owning = graph.Owners(path);
        if (testPath is not null)
        {
            classification.Mapped[path] = testPath.Tests;
            classification.MappedBuildOwners.UnionWith(owning);
            classification.Reasons.Add(path + ": selects " + string.Join(", ", testPath.Tests) + " through $.selection.testPaths.");
            return null;
        }

        if (owning.Length == 0)
        {
            if (fullBuild is not null)
            {
                return null;
            }

            return documentation is null
                ? path + ": no solution project owns it."
                : path + ": documentation patterns apply only while every tracked build file is inert, and " + nonInertBuildFile;
        }

        classification.Owners[path] = owning;
        classification.Reasons.Add(path + ": owned by " + string.Join(", ", owning) + ".");
        return null;
    }

    /// <summary>Returns the first pattern that matches <paramref name="path"/> case-sensitively, or <see langword="null"/>.</summary>
    public static string? Match(IEnumerable<string> patterns, string path) =>
        patterns.FirstOrDefault(pattern => FileSystemName.MatchesSimpleExpression(pattern, path, ignoreCase: false));

    private static SelectionPlan Full(CiConfiguration configuration, SolutionGraph graph, string reason)
    {
        // WHY: A listed project that cannot be read is still run, so its failure shows in its slice.
        var tests = graph.Tests.Concat(configuration.Slices.SelectMany(static slice => slice.Projects))
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(static test => test, static IReadOnlyList<string> (_) => [], StringComparer.Ordinal);
        return Plan(configuration, true, false, ["Full validation: " + reason], graph.Projects, tests);
    }

    private static SelectionPlan Plan(
        CiConfiguration configuration,
        bool full,
        bool documentationOnly,
        string[] reasons,
        IReadOnlyList<string> build,
        Dictionary<string, IReadOnlyList<string>> tests)
    {
        var sliced = Owned(configuration);
        var slices = configuration.Slices.Select(slice =>
        {
            SelectedTest[] selected = [.. tests
                .Where(test => slice.Projects.Contains(test.Key, StringComparer.Ordinal) || (slice.Name == configuration.DefaultSlice && !sliced.Contains(test.Key)))
                .OrderBy(static test => test.Key, StringComparer.Ordinal)
                .Select(static test => new SelectedTest(test.Key, test.Value))];
            return new SliceSelection(slice.Name, selected.Length > 0, selected);
        }).ToArray();
        return new SelectionPlan(string.Empty, null, full, build.Count > 0 || tests.Count > 0, documentationOnly, reasons, build, slices);
    }

    /// <summary>Returns the test projects that a slice without a runner of its own lists.</summary>
    private static HashSet<string> Owned(CiConfiguration configuration) =>
        configuration.Slices.Where(static slice => slice.Runner is null).SelectMany(static slice => slice.Projects).ToHashSet(StringComparer.Ordinal);

    private static void ValidateTestProject(string project, string path, HashSet<string> known, SolutionGraph graph)
    {
        if (!known.Contains(project))
        {
            throw CiConfigurationFile.Invalid(path + " names " + project + ", which is not a project of " + graph.Solution + ".");
        }

        // WHY: A project that cannot be read leaves the graph uncertain, which selects every test project.
        if (!graph.Tests.Contains(project) && !graph.Unread.Contains(project))
        {
            throw CiConfigurationFile.Invalid(path + " names " + project + ", which is not a test project.");
        }
    }

    private static void ValidateServiceProject(string project, string path, HashSet<string> known, SolutionGraph graph)
    {
        if (!known.Contains(project))
        {
            throw CiConfigurationFile.Invalid(path + " names " + project + ", which is not a project of " + graph.Solution + ".");
        }

        if (graph.Tests.Contains(project))
        {
            throw CiConfigurationFile.Invalid(path + " names " + project + ", which is a test project; a service is not.");
        }
    }

    private static string Index(int index) => index.ToString(CultureInfo.InvariantCulture);

    /// <summary>What the changed paths select so far.</summary>
    private sealed record PathClassification(
        List<string> Reasons,
        Dictionary<string, string[]> Owners,
        Dictionary<string, IReadOnlyList<string>> Mapped,
        HashSet<string> MappedBuildOwners)
    {
        /// <summary>Whether a changed path builds every project.</summary>
        public bool FullBuild { get; set; }

        /// <summary>Returns every project when a changed path builds every project, and otherwise <paramref name="affected"/>.</summary>
        public IReadOnlyList<string> Build(SolutionGraph graph, IReadOnlyList<string> affected) => FullBuild ? graph.Projects : affected;
    }
}
