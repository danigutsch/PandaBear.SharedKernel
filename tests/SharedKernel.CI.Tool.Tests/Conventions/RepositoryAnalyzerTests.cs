using System.Xml.Linq;

namespace SharedKernel.CI.Tool.Tests.Conventions;

/// <summary>Guards that every project of this repository is checked by every analyzer of this repository.</summary>
[TestScope(TestScope.Architecture)]
public static class RepositoryAnalyzerTests
{
    private const string Prefix = "SharedKernel.";

    [Fact]
    public static void The_shared_build_file_wires_every_analyzer_project()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var projects = Directory.EnumerateDirectories(Path.Combine(root, "src", "SharedKernel"), "*.Analyzers")
            .Select(static directory => Path.GetFileName(directory)[Prefix.Length..])
            .Order(StringComparer.Ordinal);

        // Act
        var wired = XDocument.Load(Path.Combine(root, "Directory.Build.props"))
            .Descendants("RepositoryAnalyzer")
            .SelectMany(static item => item.Attribute("Include")!.Value.Split(';'))
            .Where(static name => name.EndsWith(".Analyzers", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        // Assert
        wired.ShouldBe(projects, "Add a new analyzer project to RepositoryAnalyzer, so that it also checks this repository.");
    }

    [Fact]
    public static void Every_analyzer_rule_is_a_warning_or_an_error_by_default()
    {
        // Arrange
        var releases = Directory.EnumerateFiles(
            Path.Combine(PackagingConventionTestFiles.GetRepositoryRoot(), "src", "SharedKernel"), "AnalyzerReleases.Unshipped.md", SearchOption.AllDirectories);

        // Act
        var weaker = releases
            .SelectMany(File.ReadAllLines)
            .Where(static line => line.StartsWith("SK", StringComparison.Ordinal))
            .Where(static line => line.Split('|')[2].Trim() is not ("Warning" or "Error"));

        // Assert
        weaker.ShouldBeEmpty("A rule that is off or informative by default is not enforced in the repositories that use the package.");
    }
}
