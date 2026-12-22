namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>What one publication through the entry point returned and where it wrote.</summary>
/// <param name="ExitCode">The exit code of the entry point.</param>
/// <param name="OutputPath">The directory the publication wrote to.</param>
internal sealed record PublishRun(int ExitCode, string OutputPath)
{
    /// <summary>Gets the path of the published native Compose file.</summary>
    public string ComposePath => Path.Join(OutputPath, "docker-compose.yaml");
}
