namespace SharedKernel.Documentation;

/// <summary>A named, temporary placement of projects in a cluster whose project patterns do not cover them.</summary>
internal sealed class ProjectClusterPlacementException
{
    /// <summary>Exception name, unique among the exceptions of the block.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Why the projects sit in the cluster for now and what ends the exception.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Name of the cluster the projects are counted in.</summary>
    public string Cluster { get; set; } = string.Empty;

    /// <summary>Exact names of the placed projects.</summary>
    public List<string> Projects { get; set; } = [];
}
