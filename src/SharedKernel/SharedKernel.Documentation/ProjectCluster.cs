namespace SharedKernel.Documentation;

/// <summary>One cluster of a project-clusters block: the projects that belong together and the clusters they may reference.</summary>
internal sealed class ProjectCluster
{
    /// <summary>Cluster name, unique within the block.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>One sentence that says what belongs in the cluster.</summary>
    public string Scope { get; set; } = string.Empty;

    /// <summary>Project names, or name prefixes that end in <c>*</c>, of the projects in the cluster.</summary>
    public List<string> Projects { get; set; } = [];

    /// <summary>Names of the clusters whose projects this cluster's projects may reference.</summary>
    public List<string> DependsOn { get; set; } = [];
}
