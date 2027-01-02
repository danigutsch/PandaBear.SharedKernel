namespace SharedKernel.Documentation;

/// <summary>
/// Places projects in declared clusters, checks every project reference against the directions the clusters allow, and
/// builds the cluster diagram.
/// </summary>
internal static class ProjectClusterDiagram
{
    private const char Wildcard = '*';

    /// <summary>
    /// Builds the cluster diagram of a project-clusters block, followed by a table of the projects of each cluster and a table of its
    /// temporary exceptions.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="rootPath"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="block"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The declaration is invalid, a project belongs to no cluster, a reference runs in a direction that is not allowed,
    /// or a temporary exception no longer applies.
    /// </exception>
    public static string Build(string rootPath, DocumentationGeneratorBlock block)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(block);

        ValidateDeclaration(block);
        var projects = block.SourcePaths
            .SelectMany(sourcePath => ProjectReferenceMermaidDiagram.Projects(rootPath, sourcePath))
            .Select(project => (project.Name, project.References))
            .OrderBy(project => project.Name, StringComparer.Ordinal)
            .ToList();

        var problems = new List<string>();
        var placements = PlaceProjects(block, projects.Select(project => project.Name), problems);
        var usedExceptions = CheckReferences(block, projects, placements, problems);
        problems.AddRange(block.ReferenceExceptions.Except(usedExceptions).Select(exception =>
            $"Reference exception '{exception.Name}' no longer applies: '{exception.Source}' has no reference to '{exception.Target}' that needs it. Remove the exception."));
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"Generated block '{block.Name}' breaks its cluster rule:{string.Concat(problems.Select(problem => $"\n- {problem}"))}");
        }

        return Render(block, placements, usedExceptions);
    }

    /// <summary>Returns the cluster of each project under the source paths of <paramref name="block"/>, by project name.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="rootPath"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="block"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The declaration is invalid, or a project belongs to no cluster.</exception>
    public static IReadOnlyDictionary<string, string> Place(string rootPath, DocumentationGeneratorBlock block)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(block);

        ValidateDeclaration(block);
        var names = block.SourcePaths.SelectMany(source => ProjectReferenceMermaidDiagram.Projects(rootPath, source)).Select(static project => project.Name);
        List<string> problems = [];
        var placements = PlaceProjects(block, names, problems);
        return problems.Count == 0 ? placements : throw new InvalidOperationException(string.Join(' ', problems));
    }

    private static void ValidateDeclaration(DocumentationGeneratorBlock block)
    {
        Require(block, block.SourcePaths.Count > 0 && !block.SourcePaths.Exists(string.IsNullOrWhiteSpace), "requires sourcePaths");
        Require(block, block.Clusters.Count > 0, "requires clusters");
        Require(
            block,
            !block.Clusters.Exists(cluster => cluster is null) && !block.PlacementExceptions.Exists(exception => exception is null)
                && !block.ReferenceExceptions.Exists(exception => exception is null),
            "must not hold a null cluster or exception");

        var clusterNames = block.Clusters.Select(cluster => cluster.Name).ToList();
        Require(block, !clusterNames.Exists(string.IsNullOrWhiteSpace), "requires a name for every cluster");
        Require(block, IsDistinct(clusterNames), "requires unique cluster names");
        foreach (var cluster in block.Clusters)
        {
            Require(block, !string.IsNullOrWhiteSpace(cluster.Scope), $"requires a scope for cluster '{cluster.Name}'");
            var unknown = cluster.DependsOn.Find(name => name == cluster.Name || !clusterNames.Contains(name, StringComparer.Ordinal));
            Require(block, unknown is null, $"cluster '{cluster.Name}' depends on '{unknown}', which is not another declared cluster");
            var invalid = cluster.Projects.Find(pattern => string.IsNullOrWhiteSpace(pattern) || pattern.Length == 1 || pattern[..^1].Contains(Wildcard, StringComparison.Ordinal));
            Require(block, invalid is null, $"cluster '{cluster.Name}' has the project pattern '{invalid}'; a pattern is a project name or a name prefix followed by one '*'");
        }

        var duplicate = block.Clusters.SelectMany(cluster => cluster.Projects).GroupBy(pattern => pattern, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        Require(block, duplicate is null, $"declares the project pattern '{duplicate?.Key}' more than once");
        ValidateExceptions(block, clusterNames);
    }

    private static void ValidateExceptions(DocumentationGeneratorBlock block, List<string> clusterNames)
    {
        var names = block.PlacementExceptions.Select(exception => exception.Name).Concat(block.ReferenceExceptions.Select(exception => exception.Name)).ToList();
        Require(block, !names.Exists(string.IsNullOrWhiteSpace), "requires a name for every exception");
        Require(block, IsDistinct(names), "requires unique exception names");
        foreach (var exception in block.PlacementExceptions)
        {
            Require(block, !string.IsNullOrWhiteSpace(exception.Reason), $"requires a reason for exception '{exception.Name}'");
            Require(block, clusterNames.Contains(exception.Cluster, StringComparer.Ordinal), $"exception '{exception.Name}' names the cluster '{exception.Cluster}', which is not declared");
            Require(block, exception.Projects.Count > 0 && !exception.Projects.Exists(string.IsNullOrWhiteSpace), $"requires projects for exception '{exception.Name}'");
        }

        foreach (var exception in block.ReferenceExceptions)
        {
            Require(block, !string.IsNullOrWhiteSpace(exception.Reason), $"requires a reason for exception '{exception.Name}'");
            Require(
                block,
                !string.IsNullOrWhiteSpace(exception.Source) && !string.IsNullOrWhiteSpace(exception.Target),
                $"requires source and target for exception '{exception.Name}'");
        }
    }

    private static void Require(DocumentationGeneratorBlock block, bool condition, string requirement)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Generated block '{block.Name}' {requirement}.");
        }
    }

    private static bool IsDistinct(List<string> values) => values.Distinct(StringComparer.Ordinal).Count() == values.Count;

    private static Dictionary<string, string> PlaceProjects(DocumentationGeneratorBlock block, IEnumerable<string> projects, List<string> problems)
    {
        var placements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var project in projects)
        {
            var cluster = block.PlacementExceptions.Find(exception => exception.Projects.Contains(project, StringComparer.Ordinal))?.Cluster
                ?? block.Clusters
                    .SelectMany(candidate => candidate.Projects.Where(pattern => Matches(pattern, project)).Select(pattern => (candidate.Name, Pattern: pattern)))
                    .OrderByDescending(match => Specificity(match.Pattern))
                    .Select(match => match.Name)
                    .FirstOrDefault();
            if (cluster is null)
            {
                problems.Add($"Project '{project}' belongs to no cluster. Add it to the projects of one cluster.");
            }
            else if (!placements.TryAdd(project, cluster))
            {
                problems.Add($"Project name '{project}' occurs more than once under {string.Join(", ", block.SourcePaths)}.");
            }
        }

        problems.AddRange(
            from exception in block.PlacementExceptions
            from project in exception.Projects
            where !placements.ContainsKey(project)
            select $"Placement exception '{exception.Name}' no longer applies: '{project}' is not a project under {string.Join(", ", block.SourcePaths)}. Remove it from the exception.");
        return placements;
    }

    private static bool Matches(string pattern, string project) => pattern[^1] == Wildcard
        ? project.StartsWith(pattern[..^1], StringComparison.Ordinal)
        : string.Equals(pattern, project, StringComparison.Ordinal);

    // A full name beats a prefix of the same length, and a longer prefix beats a shorter one.
    private static int Specificity(string pattern) => pattern[^1] == Wildcard ? (pattern.Length - 1) * 2 : (pattern.Length * 2) + 1;

    private static List<ProjectClusterReferenceException> CheckReferences(
        DocumentationGeneratorBlock block,
        List<(string Name, IReadOnlyList<string> References)> projects,
        Dictionary<string, string> placements,
        List<string> problems)
    {
        var allowed = block.Clusters.ToDictionary(cluster => cluster.Name, cluster => cluster.DependsOn, StringComparer.Ordinal);
        var usedExceptions = new List<ProjectClusterReferenceException>();
        var crossings =
            from project in projects
            from reference in project.References.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            where placements.ContainsKey(project.Name) && placements.ContainsKey(reference)
            let source = placements[project.Name]
            let target = placements[reference]
            where source != target && !allowed[source].Contains(target, StringComparer.Ordinal)
            select (Project: project.Name, Reference: reference, Source: source, Target: target);
        foreach (var crossing in crossings)
        {
            var exception = block.ReferenceExceptions.Find(candidate => candidate.Source == crossing.Project && candidate.Target == crossing.Reference);
            if (exception is null)
            {
                problems.Add(
                    $"'{crossing.Project}' ({crossing.Source}) references '{crossing.Reference}' ({crossing.Target}), "
                    + $"but {crossing.Source} may not depend on {crossing.Target}.");
            }
            else
            {
                usedExceptions.Add(exception);
            }
        }

        return usedExceptions;
    }

    private static string Render(DocumentationGeneratorBlock block, Dictionary<string, string> placements, List<ProjectClusterReferenceException> usedExceptions)
    {
        var nodes = block.Clusters.Select(cluster =>
            $"    {MermaidDiagram.NodeId(cluster.Name)}[\"{MermaidText(cluster.Name)}<br/>{MermaidText(cluster.Scope)}<br/>"
            + $"{placements.Values.Count(name => name == cluster.Name)} projects\"]");
        var allowedEdges = block.Clusters.SelectMany(cluster => cluster.DependsOn.Select(target =>
            $"    {MermaidDiagram.NodeId(cluster.Name)} --> {MermaidDiagram.NodeId(target)}"));
        var temporaryEdges = usedExceptions
            .Select(exception => (Source: placements[exception.Source], Target: placements[exception.Target]))
            .Distinct()
            .Select(edge => $"    {MermaidDiagram.NodeId(edge.Source)} -.->|temporary exception| {MermaidDiagram.NodeId(edge.Target)}");
        var diagram = MermaidDiagram.Build(MermaidDiagram.TopBottom, [.. nodes, .. allowedEdges, .. temporaryEdges]);
        var projectRows = block.Clusters.Select(cluster =>
        {
            var names = string.Join(", ", placements.Where(placement => placement.Value == cluster.Name).Select(placement => $"`{placement.Key}`"));
            return $"| {TableText(cluster.Name)} | {(names.Length == 0 ? "none" : names)} |";
        });
        string[] lines = [diagram, string.Empty, "| Cluster | Projects |", "| --- | --- |", .. projectRows];
        if (block.PlacementExceptions.Count + block.ReferenceExceptions.Count == 0)
        {
            return string.Join('\n', lines);
        }

        var placementRows = block.PlacementExceptions.Select(exception =>
            Row(exception.Name, $"{string.Join(", ", exception.Projects.Select(project => $"`{project}`"))} counted in {exception.Cluster}", exception.Reason));
        var referenceRows = block.ReferenceExceptions.Select(exception => Row(
            exception.Name,
            $"`{exception.Source}` ({placements[exception.Source]}) references `{exception.Target}` ({placements[exception.Target]})",
            exception.Reason));
        return string.Join('\n', [.. lines, string.Empty, "| Temporary exception | Applies to | Reason |", "| --- | --- | --- |", .. placementRows, .. referenceRows]);
    }

    private static string Row(string name, string appliesTo, string reason) => $"| `{TableText(name)}` | {TableText(appliesTo)} | {TableText(reason)} |";

    private static string MermaidText(string value) => value.Replace("\"", "#quot;", StringComparison.Ordinal);

    private static string TableText(string value) => value.Replace("|", "\\|", StringComparison.Ordinal);
}
