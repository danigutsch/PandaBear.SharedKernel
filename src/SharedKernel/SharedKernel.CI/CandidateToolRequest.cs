namespace SharedKernel.CI;

/// <summary>The resolved options of one installation of pinned tools.</summary>
/// <param name="Staging">The pin, and the feed that receives its packages before a tool is installed.</param>
/// <param name="Manifest">The .NET tool manifest that names the tools and their versions.</param>
/// <param name="ToolPath">The directory that the tools are installed in, such as the one of the account's global tools.</param>
/// <param name="Tools">The package IDs to install, in any case, or none for every tool of the manifest whose package ID starts with <c>PandaBear.SharedKernel.</c>.</param>
/// <param name="Force">Whether to install. Otherwise the installation is only planned.</param>
public sealed record CandidateToolRequest(CandidateStagingRequest Staging, string Manifest, string ToolPath, IReadOnlyList<string> Tools, bool Force);
