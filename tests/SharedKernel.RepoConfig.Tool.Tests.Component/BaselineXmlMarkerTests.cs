using System.Xml.Linq;
using static SharedKernel.RepoConfig.Tool.Tests.Component.BaselineTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests that the <c>baseline</c> commands own MSBuild files, whose marker is an XML comment.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class BaselineXmlMarkerTests
{
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n";
    private const string Project = "<Project>\n  <PropertyGroup>\n    <Marked>yes</Marked>\n  </PropertyGroup>\n</Project>\n";
    private const string Marker = "<!-- Managed by sharedkernel-repo baseline (sha256 ";

    [Theory]
    [InlineData("tests/Directory.Build.props", "")]
    [InlineData("tests/Directory.Build.props", Declaration)]
    [InlineData("build/Shared.targets", "")]
    [InlineData("build/Shared.TARGETS", Declaration)]
    [InlineData("build/Inline.props", "<?xml version=\"1.0\"?>")]
    public async Task Apply_marks_an_msbuild_file_with_an_XML_comment_after_its_declaration_and_verify_accepts_it(string path, string declaration)
    {
        // Arrange
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, declaration + Project);

        // Act
        var (exitCode, _, error) = await Run(workspace, "apply", force: true);
        var verification = await Run(workspace, "verify");

        // Assert
        error.ShouldBe(string.Empty);
        exitCode.ShouldBe(0);
        var written = workspace.ReadFile(path);
        written.ShouldStartWith(declaration + Marker, StringComparison.Ordinal, "The declaration stays first, because nothing may precede it.");
        written.ShouldEndWith("-->\n" + Project, StringComparison.Ordinal, "The content follows the marker unchanged.");
        var document = XDocument.Parse(written);
        document.Root.ShouldNotBeNull().Element("PropertyGroup").ShouldNotBeNull().Element("Marked").ShouldNotBeNull().Value.ShouldBe("yes");
        verification.Error.ShouldBe(string.Empty);
        verification.ExitCode.ShouldBe(0, "The applied file is current.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(Declaration)]
    public async Task An_msbuild_file_is_outdated_after_its_source_changed_and_a_conflict_after_a_hand_edit(string declaration)
    {
        // Arrange
        const string path = "tests/Directory.Build.props";
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, declaration + Project);
        _ = await Run(workspace, "apply", force: true);
        workspace.WriteFile(OneSource, declaration + Project.Replace("yes", "again", StringComparison.Ordinal));

        // Act
        var outdated = await Run(workspace, "apply", force: true);
        workspace.WriteFile(path, workspace.ReadFile(path).Replace("again", "by hand", StringComparison.Ordinal));
        workspace.WriteFile(OneSource, declaration + Project);
        var modified = await Run(workspace, "apply", force: true);

        // Assert
        outdated.Error.ShouldBe(string.Empty);
        outdated.Output.ShouldContain($"Updated {path}.", StringComparison.Ordinal, "An unedited file follows its source.");
        modified.ExitCode.ShouldBe(1);
        modified.Error.ShouldBe($"conflict: {path} was edited after the baseline wrote it; set overwriteExisting on its entry to replace it.\n");
        workspace.ReadFile(path).ShouldContain("by hand", StringComparison.Ordinal, "The edit is preserved.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(Declaration)]
    public async Task MSBuild_reads_a_property_from_a_marked_file(string declaration)
    {
        // Arrange
        using var workspace = CreateWorkspaceWithOneSourcedFile("tests/Directory.Build.props", declaration + Project);
        workspace.WriteFile("tests/App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        _ = await Run(workspace, "apply", force: true);

        // Act
        var (exitCode, output, error) = await EvaluateProperty(workspace, "tests/App/App.csproj", "Marked");

        // Assert
        exitCode.ShouldBe(0, output + error);
        output.Trim().ShouldBe("yes", "The marker is a comment to MSBuild, so the file's property is set.");
    }

    [Fact]
    public async Task Apply_puts_the_marker_first_when_the_XML_declaration_of_the_source_does_not_end()
    {
        // Arrange
        const string path = "build/Broken.props";
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, "<?xml version=\"1.0\"\n" + Project);

        // Act
        var (exitCode, _, error) = await Run(workspace, "apply", force: true);
        var verification = await Run(workspace, "verify");

        // Assert
        error.ShouldBe(string.Empty);
        exitCode.ShouldBe(0);
        workspace.ReadFile(path).ShouldStartWith(Marker, StringComparison.Ordinal, "Without the end of a declaration nothing says where the marker could follow it.");
        verification.ExitCode.ShouldBe(0, "The baseline reads the marker where it wrote it.");
    }

    [Fact]
    public async Task An_msbuild_file_without_the_marker_is_unmanaged()
    {
        // Arrange
        const string path = "tests/Directory.Build.props";
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, Project);
        workspace.WriteFile(path, "<!-- Another comment. -->\n" + Project);

        // Act
        var (exitCode, _, error) = await Run(workspace, "verify");

        // Assert
        exitCode.ShouldBe(1);
        error.ShouldBe("Repository baseline verification failed:\n" + $"- {path}: exists without the baseline marker.\n");
    }

    [Theory]
    [InlineData("App.slnx")]
    [InlineData("App.sln")]
    [InlineData("src/App/App.csproj")]
    [InlineData("src/App/App.CSPROJ")]
    public async Task Baseline_commands_reject_a_file_that_tools_rewrite(string path)
    {
        // Arrange
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, Project);

        // Act
        var (exitCode, output, error) = await Run(workspace, "verify");

        // Assert
        exitCode.ShouldBe(1);
        output.ShouldBe(string.Empty);
        error.ShouldContain("$.baseline.files[0].path", StringComparison.Ordinal);
        error.ShouldContain("a solution or project file, which tools rewrite", StringComparison.Ordinal);
    }
}
