using System.Xml.Linq;

namespace SharedKernel.Versioning.Tests.Component;

/// <summary>
/// Tests which projects the package planner packs as candidates.
/// </summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.VersioningCapability)]
public static class PackagedToolTests
{
    // Shipping the vault manager is a separate decision, so candidates do not pack it.
    private const string VaultManagerProject = "tools/SharedKernel.VaultManager.Tool/SharedKernel.VaultManager.Tool.csproj";

    [Fact]
    public static void Candidates_pack_every_dotnet_tool_project_except_the_vault_manager()
    {
        // Arrange
        var root = RepositoryRoot.Locate("SharedKernel.slnx");
        var toolProjects = Directory.GetFiles(Path.Combine(root, "tools"), "*.csproj", SearchOption.AllDirectories)
            .Where(static project => XDocument.Load(project).Descendants()
                .Any(static element => element.Name.LocalName == "PackAsTool" && element.Value.Trim() == "true"))
            .Select(project => Path.GetRelativePath(root, project).Replace('\\', '/'))
            .Where(static project => project != VaultManagerProject)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Act
        var packedProjects = PackPlanner.FindProjects(root)
            .Select(project => Path.GetRelativePath(root, project).Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);
        var unpackedTools = toolProjects.Where(project => !packedProjects.Contains(project)).ToArray();

        // Assert
        toolProjects.ShouldNotBeEmpty();
        unpackedTools.ShouldBe([]);
        packedProjects.ShouldNotContain(VaultManagerProject);
    }

    [Theory]
    [InlineData("tools", "<PackageId>Sample.Tool</PackageId>", true)]
    [InlineData("tests", "<PackageId>Sample.Testing</PackageId>", true)]
    [InlineData("tools", "<PackageId>Sample.Tool</PackageId><IsPackable>false</IsPackable>", false)]
    [InlineData("tools", "<PackageId>Sample.Tool</PackageId><PackInCandidate>false</PackInCandidate>", false)]
    [InlineData("tools", "<PackageId></PackageId>", false)]
    [InlineData("tests", "<IsPackable>true</IsPackable>", false)]
    [InlineData("samples", "<PackageId>Sample</PackageId>", false)]
    [InlineData("tools/Sample/obj", "<PackageId>Sample.Tool</PackageId>", false)]
    public static void A_project_outside_the_library_directory_is_packed_when_it_names_a_package_and_does_not_opt_out(
        string directory, string properties, bool packed)
    {
        // Arrange
        using var repository = new TemporaryReleasePrepDirectory();
        Directory.CreateDirectory(Path.Combine(repository.Root, "src", "SharedKernel"));
        var project = Path.Combine(repository.Root, directory, "Probe", "Probe.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(project)!);
        File.WriteAllText(project, "<Project><PropertyGroup>" + properties + "</PropertyGroup></Project>");

        // Act
        var projects = PackPlanner.FindProjects(repository.Root);

        // Assert
        projects.Contains(project).ShouldBe(packed);
    }

    [Fact]
    public static void Candidates_include_every_packable_consumer_test_support_project()
    {
        // Arrange
        var root = RepositoryRoot.Locate("SharedKernel.slnx");
        var supportProjects = Directory.GetFiles(Path.Combine(root, "tests"), "*.csproj", SearchOption.AllDirectories)
            .Where(static project => XDocument.Load(project).Descendants("PackageId")
                .Any(static element => element.Value.StartsWith("PandaBear.SharedKernel.", StringComparison.Ordinal)))
            .Where(static project => !XDocument.Load(project).Descendants("IsPackable")
                .Any(static element => element.Value.Trim() == "false"))
            .ToArray();

        // Act
        var packed = PackPlanner.FindProjects(root).ToHashSet(StringComparer.Ordinal);
        var missing = supportProjects.Where(project => !packed.Contains(project)).ToArray();

        // Assert
        supportProjects.ShouldNotBeEmpty();
        missing.ShouldBeEmpty();
    }
}
