namespace SharedKernel.Documentation;

/// <summary>A named, temporary allowance for one project reference in a direction the clusters do not allow.</summary>
internal sealed class ProjectClusterReferenceException
{
    /// <summary>Exception name, unique among the exceptions of the block.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Why the reference exists for now and what ends the exception.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Exact name of the referencing project.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Exact name of the referenced project.</summary>
    public string Target { get; set; } = string.Empty;
}
