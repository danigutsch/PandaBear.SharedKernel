using System.Xml.Linq;
using static SharedKernel.RepoConfig.Tool.Tests.Component.NewTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the opt-in .NET central package settings and caller-owned tool manifest.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class DotnetPackageSeedCommandTests
{
    private const string ManifestPath = ".config/dotnet-tools.json";
    private const string CentralPath = "Directory.Packages.props";
    private const string Manifest = """
        {
          "version": 1,
          "isRoot": true,
          "tools": {
            "pandabear.sharedkernel.ci.tool": { "version": "1.2.3-preview.4", "commands": ["ci"] },
            "pandabear.sharedkernel.repoconfig.tool": { "version": "2.3.4", "commands": ["repo"] },
            "pandabear.sharedkernel.versioning.tool": { "version": "3.4.5", "commands": ["release"] },
            "owner.custom.tool": { "version": "4.5.6", "commands": ["owner-tool"], "rollForward": true }
          }
        }
        """;

    [Fact]
    public async Task New_and_seed_drift_use_the_same_central_package_and_tool_seeds()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var policy = new TemporaryRepoConfigWorkspace();
        policy.WriteFile("tools.json", Manifest.ReplaceLineEndings("\r\n"));
        var source = Path.GetRelativePath(Path.GetTempPath(), Path.Combine(policy.RootPath, "tools.json"));
        string[] selection = ["--feature", "central-packages", "--feature", "tool-manifest", "--tool-manifest-source", source];

        // Act
        var preview = await Run(repo, ["--language", "dotnet", "--feature", "readme", .. selection]);
        var empty = !Directory.EnumerateFileSystemEntries(repo.RootPath).Any();
        var apply = await Run(repo, ["--language", "dotnet", "--feature", "readme", .. selection, "--force"]);
        var current = await SeedDrift(repo, selection);

        // Assert
        preview.ExitCode.ShouldBe(0, preview.Error);
        preview.Output.ShouldContain("preview: would create " + ManifestPath, StringComparison.Ordinal);
        empty.ShouldBeTrue();
        apply.ExitCode.ShouldBe(0, apply.Error);
        repo.ReadFile(ManifestPath).ShouldBe(Manifest.ReplaceLineEndings("\n"));
        XDocument.Parse(repo.ReadFile(CentralPath)).Root!.Element("PropertyGroup")!.Element("ManagePackageVersionsCentrally")!.Value.ShouldBe("true");
        current.ExitCode.ShouldBe(0, current.Error);
        current.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).ShouldBe(
            ["current: " + CentralPath, "current: " + ManifestPath]);
    }

    [Theory]
    [InlineData("--feature", "tool-manifest", "requires --tool-manifest-source")]
    [InlineData("--tool-manifest-source", "missing.json", "requires the tool-manifest feature")]
    public async Task Selection_and_source_must_be_supplied_together(string option, string value, string reason)
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();

        // Act
        var creation = await Run(repo, "--language", "dotnet", "--feature", "readme", option, value, "--force");
        var drift = await SeedDrift(repo, "--feature", "central-packages", option, value);

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain(reason, StringComparison.Ordinal);
        drift.ExitCode.ShouldBe(1);
        drift.Error.ShouldContain(reason, StringComparison.Ordinal);
        Directory.EnumerateFileSystemEntries(repo.RootPath).ShouldBeEmpty();
    }

    [Fact]
    public async Task Original_seed_drift_overload_compares_settings_without_a_manifest()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var output = new InvariantStringWriter();
        var creation = await Run(repo, "--language", "dotnet", "--feature", "readme", "--feature", "central-packages", "--force");

        // Act
        var status = await RepositorySeedDrift.Run(repo.RootPath, null, null, ["central-packages"], output, TestContext.Current.CancellationToken);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        status.ShouldBe(0);
        output.ToString().ShouldBe("current: " + CentralPath + Environment.NewLine);
        repo.FileExists(ManifestPath).ShouldBeFalse();
    }

    [Fact]
    public async Task Drift_detects_missing_settings_and_different_owner_pins_without_writing()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var policy = new TemporaryRepoConfigWorkspace();
        var source = Path.Combine(policy.RootPath, "tools.json");
        policy.WriteFile("tools.json", Manifest);
        repo.WriteFile(ManifestPath, "owner version");

        // Act
        var drift = await SeedDrift(repo, "--feature", "central-packages", "--feature", "tool-manifest", "--tool-manifest-source", source);

        // Assert
        drift.ExitCode.ShouldBe(1);
        drift.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).ShouldBe(
            ["missing: " + CentralPath, "different: " + ManifestPath]);
        repo.FileExists(CentralPath).ShouldBeFalse();
        repo.ReadFile(ManifestPath).ShouldBe("owner version");
    }

    [Theory]
    [InlineData(CentralPath)]
    [InlineData(ManifestPath)]
    public async Task Existing_owner_file_aborts_preview_and_force(string path)
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var policy = new TemporaryRepoConfigWorkspace();
        policy.WriteFile("tools.json", Manifest);
        var source = Path.Combine(policy.RootPath, "tools.json");
        repo.WriteFile(path, "owner edits");
        string[] options = ["--language", "dotnet", "--feature", "readme", "--feature", "central-packages", "--feature", "tool-manifest",
            "--tool-manifest-source", source];

        // Act
        var preview = await Run(repo, options);
        var apply = await Run(repo, [.. options, "--force"]);

        // Assert
        preview.ExitCode.ShouldBe(1);
        preview.Error.ShouldContain("conflict: " + path, StringComparison.Ordinal);
        apply.ExitCode.ShouldBe(1);
        apply.Error.ShouldContain("conflict: " + path, StringComparison.Ordinal);
        repo.ReadFile(path).ShouldBe("owner edits");
        repo.FileExists("README.md").ShouldBeFalse();
    }
}
