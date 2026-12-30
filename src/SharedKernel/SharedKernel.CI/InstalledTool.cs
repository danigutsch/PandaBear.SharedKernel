namespace SharedKernel.CI;

/// <param name="Version">The version that the tool directory records.</param>
/// <param name="Commands">The commands that the tool provides.</param>
internal sealed record InstalledTool(string Version, IReadOnlyList<string> Commands);
