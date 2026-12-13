namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Writes a small repository with a readme, two guides, a draft, and a picture.</summary>
internal static class LinkRepository
{
    /// <summary>Writes the files and the link configuration.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="include">The include patterns as a JSON array.</param>
    /// <param name="exclude">The exclude patterns as a JSON array.</param>
    public static void Write(string root, string include, string exclude)
    {
        Directory.CreateDirectory(Path.Combine(root, ".config"));
        Directory.CreateDirectory(Path.Combine(root, "docs", "drafts"));
        Directory.CreateDirectory(Path.Combine(root, "docs", "images"));
        File.WriteAllText(
            Path.Combine(root, ".config", "sharedkernel-repo.json"),
            $$$"""{"version":1,"links":{"include":{{{include}}},"exclude":{{{exclude}}}}}""");
        File.WriteAllText(Path.Combine(root, "README.md"), "[guide](docs/guide.md)\n");
        File.WriteAllText(Path.Combine(root, "docs", "guide.md"), "# Guide\n");
        File.WriteAllText(Path.Combine(root, "docs", "setup.md"), "[guide](guide.md#guide)\n");
        File.WriteAllText(Path.Combine(root, "docs", "drafts", "idea.md"), "# Idea\n");
        File.WriteAllText(Path.Combine(root, "docs", "images", "logo.png"), "picture");
    }
}
