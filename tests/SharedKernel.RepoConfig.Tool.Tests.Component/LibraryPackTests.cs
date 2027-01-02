using System.Text.Json;
using System.Xml.Linq;
using SharedKernel.CI;
using static SharedKernel.RepoConfig.Tool.Tests.Component.NewTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Guards that the pack <c>packs/library</c> gives a repository that the tools and the build accept.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class LibraryPackTests
{
    private const string Revision = "0123456789abcdef0123456789abcdef01234567";

    private static readonly string[] Options =
    [
        "--name", "Example", "--language", "dotnet", "--sdk-version", "11.0.101", "--forge", "github",
        "--feature", "readme", "--feature", "gitignore", "--feature", "gitattributes", "--feature", "hooks",
        "--feature", "git-config", "--feature", "global-json", "--feature", "nuget-config",
        "--nuget-local-feed", ".local/sharedkernel-feed", "--nuget-local-package", "PandaBear.SharedKernel.*",
        "--pack", Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "packs", "library"),
        "--pack-value", "authors=Example Authors", "--pack-value", "license=MIT", "--pack-value", "repositoryUrl=https://github.com/owner/name",
        "--pack-value", "scope=Libraries for examples.", "--pack-value", "packagePrefix=Example",
        "--pack-value", "sharedKernelVersion=1.2.3-alpha.4", "--pack-value", "sharedKernelRevision=" + Revision,
    ];

    [Fact]
    public async Task The_new_repository_passes_the_baseline_and_configures_the_ci_tool()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        var creation = await Run(workspace, [.. Options, "--force"]);
        var verification = await BaselineVerify(workspace);
        var configuration = await CiConfigurationFile.Read(workspace.RootPath, TestContext.Current.CancellationToken);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        verification.ExitCode.ShouldBe(0, verification.Error);
        configuration.Solution.ShouldBe("Example.slnx");
        configuration.Coverage.ShouldNotBeNull().Include.ShouldBe(["src/*.cs", "tools/*.cs"], "A build file or a README holds no executable code, so the coverage check must not ask for its coverage.");
        var protection = await BranchProtection.Read(workspace.RootPath, TestContext.Current.CancellationToken);
        protection.RequiredChecks.ShouldBe(["PR Metadata / Validate squash header", "Validate / Require every selected job", "Secret scan / Secret scan"]);
        workspace.FileExists("Example.slnx").ShouldBeTrue();
        workspace.ReadFile("AGENTS.md").ShouldContain("Libraries for examples.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_shared_workflow_is_pinned_and_exists()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        var workflows = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), ".github", "workflows");

        // Act
        var creation = await Run(workspace, [.. Options, "--force"]);
        var references = Directory.EnumerateFiles(Path.Combine(workspace.RootPath, ".github", "workflows"))
            .SelectMany(File.ReadLines)
            .Where(static line => line.Contains("uses:", StringComparison.Ordinal))
            .Select(static line => line.Split('/')[^1].Split('@'))
            .ToArray();

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        references.Length.ShouldBe(6);
        references.Where(static reference => reference[1] != Revision).ShouldBeEmpty();
        references.Where(reference => !File.Exists(Path.Combine(workflows, reference[0]))).ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_package_of_the_build_has_a_version_that_this_repository_uses_too()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        var own = CentralPackageVersions.Read(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "Directory.Packages.props"));

        // Act
        var creation = await Run(workspace, [.. Options, "--force"]);
        var versions = CentralPackageVersions.Read(Path.Combine(workspace.RootPath, "Directory.Packages.props"));
        string[] files = ["Directory.Build.targets", "src/Directory.Build.props", "tests/Directory.Build.props"];
        var references = files.SelectMany(file => XDocument.Parse(workspace.ReadFile(file)).Descendants("PackageReference"))
            .Select(static reference => reference.Attribute("Include")!.Value)
            .ToArray();
        var outdated = versions.Where(version => !version.Key.StartsWith("PandaBear.", StringComparison.Ordinal) && version.Value != own[version.Key]);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        references.Except(versions.Keys, StringComparer.Ordinal).ShouldBeEmpty();
        outdated.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Authors", "Example Authors")]
    [InlineData("Company", "Example Authors")]
    [InlineData("Copyright", "Copyright (c) Example Authors")]
    [InlineData("PackageLicenseExpression", "MIT")]
    [InlineData("RepositoryUrl", "https://github.com/owner/name")]
    [InlineData("ComputedSemVer", "0.1.0-alpha.0")]
    public async Task Every_package_has_the_details_that_a_release_needs(string property, string expected)
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        var creation = await Run(workspace, [.. Options, "--force"]);
        var properties = XDocument.Parse(workspace.ReadFile("Directory.Build.props")).Descendants(property);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        properties.ShouldHaveSingleItem().Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("[*.{cs,vb}]", "[*.{cs,vb}]")]
    [InlineData("[*.cs]", "[*.cs]")]
    [InlineData("[{tests/**.cs,samples/PackagedQuality/**.cs}]", "[tests/**.cs]")]
    public async Task The_code_style_is_the_one_of_this_repository(string ownSection, string section)
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        var own = await File.ReadAllLinesAsync(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), ".editorconfig"), TestContext.Current.CancellationToken);

        // Act
        var creation = await Run(workspace, [.. Options, "--force"]);
        var settings = EditorConfigSection.Read(workspace.ReadFile(".editorconfig").Split('\n'), section);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        settings.ShouldNotBeEmpty();
        settings.ShouldBe(EditorConfigSection.Read(own, ownSection));
    }

    [Fact]
    public async Task The_metrics_limits_are_the_ones_of_this_repository()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        const string path = ".config/code-metrics/targets.json";

        // Act
        var creation = await Run(workspace, [.. Options, "--force"]);
        using var limits = JsonDocument.Parse(workspace.ReadFile(path));
        using var own = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), path), TestContext.Current.CancellationToken));

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        JsonElement.DeepEquals(limits.RootElement, own.RootElement).ShouldBeTrue();
    }
}
