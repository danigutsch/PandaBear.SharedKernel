namespace SharedKernel.Packages;

/// <summary>One tool of the <c>mise.tools</c> list, selected for the whole account.</summary>
/// <param name="Name">The mise name of the tool, such as <c>node</c>.</param>
/// <param name="Version">The version, or its leading parts, such as <c>24</c>.</param>
internal sealed record MiseTool(string Name, string Version)
{
    /// <summary>Reports whether <paramref name="version"/> is the declared version or one that it starts.</summary>
    internal bool Accepts(string version) =>
        version == Version || version.StartsWith(Version + ".", StringComparison.Ordinal);
}
