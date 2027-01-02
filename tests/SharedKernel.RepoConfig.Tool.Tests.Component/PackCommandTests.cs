using static SharedKernel.RepoConfig.Tool.Tests.Component.NewTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests how <c>new</c> reads a pack and what it refuses.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class PackCommandTests
{
    private const string Manifest = """
        {
          "version": 1,
          "id": "team",
          "values": [{ "name": "team", "description": "the team that owns the repository" }],
          "files": [{ "source": "owners.txt", "path": "docs/owners.txt" }]
        }
        """;

    [Fact]
    public async Task A_template_gets_the_name_and_the_values()
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest);
        pack.WriteFile("owners.txt", "@@repositoryName@@ belongs to @@team@@.\r\n");

        // Act
        var creation = await Run(workspace, "--name", "example", "--feature", "readme", "--pack", pack.RootPath, "--pack-value", "team=Blue = best", "--force");

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        workspace.ReadFile("docs/owners.txt").ShouldBe("example belongs to Blue = best.\n");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("github", true)]
    [InlineData("forgejo", false)]
    public async Task A_file_for_one_forge_is_written_only_there(string? forge, bool expected)
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest.Replace("docs/owners.txt\"", "docs/owners.txt\", \"forge\": \"github\"", StringComparison.Ordinal));
        pack.WriteFile("owners.txt", "@@team@@\n");
        string[] option = forge is null ? [] : ["--forge", forge];

        // Act
        var creation = await Run(workspace, ["--feature", "readme", "--pack", pack.RootPath, "--pack-value", "team=Blue", .. option, "--force"]);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        workspace.FileExists("docs/owners.txt").ShouldBe(expected);
    }

    [Fact]
    public async Task The_labels_are_ready_to_be_synchronized()
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", """{ "version": 1, "id": "labels", "files": [], "labels": [{ "name": "team: blue", "color": "1d76db", "description": "Blue" }] }""");

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--pack", pack.RootPath, "--force");
        var verification = await BaselineVerify(workspace);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        workspace.ReadFile(".config/sharedkernel-repo.json").ShouldContain("\"team: blue\"", StringComparison.Ordinal);
        verification.ExitCode.ShouldBe(0, verification.Error);
    }

    [Theory]
    [InlineData("registry.example/sdk:1", 1)]
    [InlineData("registry.example/sdk:1@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", 0)]
    public async Task An_image_has_to_be_pinned_by_digest(string image, int expected)
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest.Replace("the repository\" }", "the repository\", \"kind\": \"image\" }", StringComparison.Ordinal));
        pack.WriteFile("owners.txt", "@@team@@\n");

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--pack", pack.RootPath, "--pack-value", "team=" + image, "--force");

        // Assert
        creation.ExitCode.ShouldBe(expected, creation.Error);
    }

    [Theory]
    [InlineData("main", 1)]
    [InlineData("0123456789ABCDEF0123456789abcdef01234567", 1)]
    [InlineData("0123456789abcdef0123456789abcdef01234567", 0)]
    public async Task A_commit_has_to_be_a_full_sha(string commit, int expected)
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest.Replace("the repository\" }", "the repository\", \"kind\": \"commit\" }", StringComparison.Ordinal));
        pack.WriteFile("owners.txt", "@@team@@\n");

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--pack", pack.RootPath, "--pack-value", "team=" + commit, "--force");

        // Assert
        creation.ExitCode.ShouldBe(expected, creation.Error);
        workspace.FileExists("docs/owners.txt").ShouldBe(expected == 0);
    }

    [Theory]
    [InlineData("example", "@@repositoryName@@.slnx", 0)]
    [InlineData(".git", "@@repositoryName@@/config", 1)]
    public async Task The_name_of_the_repository_in_a_path_keeps_the_path_safe(string name, string path, int expected)
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest.Replace("docs/owners.txt", path, StringComparison.Ordinal));
        pack.WriteFile("owners.txt", "@@team@@\n");

        // Act
        var creation = await Run(workspace, "--name", name, "--feature", "readme", "--pack", pack.RootPath, "--pack-value", "team=Blue", "--force");

        // Assert
        creation.ExitCode.ShouldBe(expected, creation.Error);
        workspace.FileExists("example.slnx").ShouldBe(expected == 0);
    }

    [Fact]
    public async Task A_value_without_its_pack_is_refused()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--pack-value", "team=Blue", "--force");

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain("no selected pack has this value", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Drift_compares_the_files_with_the_same_values()
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest);
        pack.WriteFile("owners.txt", "@@team@@\n");
        await Run(workspace, "--feature", "readme", "--pack", pack.RootPath, "--pack-value", "team=Blue", "--force");

        // Act
        var same = await SeedDrift(workspace, "--pack", pack.RootPath, "--pack-value", "team=Blue");
        var other = await SeedDrift(workspace, "--pack", pack.RootPath, "--pack-value", "team=Red");

        // Assert
        same.ExitCode.ShouldBe(0, same.Error);
        other.ExitCode.ShouldBe(1);
        other.Output.ShouldContain("different: docs/owners.txt", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"version\": 1", "\"version\": 2", "$.version must be 1")]
    [InlineData("\"id\": \"team\"", "\"id\": \"a b\"", "$.id must be")]
    [InlineData("\"id\": \"team\"", "\"id\": \"team\", \"language\": \"cobol\"", "$.language must be one of")]
    [InlineData("\"id\": \"team\"", "\"id\": \"team\", \"language\": \"dotnet\"", "pack 'team' needs --language dotnet")]
    [InlineData("\"id\": \"team\"", "\"id\": \"team\", \"labels\": [{ \"name\": \"a\", \"color\": \"red\", \"description\": \"\" }]", ".color must be six")]
    [InlineData("\"id\": \"team\"", "\"id\": \"team\", \"requiredChecks\": [\"a\", \"a\"]", "$.requiredChecks repeats a check")]
    [InlineData("docs/owners.txt", "../owners.txt", "without a .git directory")]
    [InlineData("docs/owners.txt", ".git/hooks/pre-commit", "without a .git directory")]
    [InlineData("docs/owners.txt", ".git./hooks/pre-commit", "without a .git directory")]
    [InlineData("docs/owners.txt", ".git /config", "without a .git directory")]
    [InlineData("docs/owners.txt", "GIT~1/config", "without a .git directory")]
    [InlineData("docs/owners.txt", ".config/sharedkernel-repo.json.", "without a .git directory")]
    [InlineData("docs/owners.txt", "README.md", "two of the selected features and packs write README.md")]
    [InlineData("docs/owners.txt", ".config/sharedkernel-repo.json", "two of the selected features and packs write")]
    [InlineData("docs/owners.txt\"", "docs/owners.txt\", \"forge\": \"other\"", "forge must be github or forgejo")]
    [InlineData("owners.txt\", \"path", "missing.txt\", \"path", "does not exist")]
    [InlineData("\"name\": \"team\"", "\"name\": \"repositoryName\"", "repositoryName is taken")]
    [InlineData("the repository\" }", "the repository\", \"kind\": \"number\" }", "kind must be text, image or commit")]
    [InlineData("the repository\" }", "the repository\" }, { \"name\": \"team\", \"description\": \"again\" }", "a name is repeated")]
    public async Task A_pack_that_does_not_fit_is_refused(string valid, string changed, string expected)
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest.Replace(valid, changed, StringComparison.Ordinal));
        pack.WriteFile("owners.txt", "@@team@@\n");

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--pack", pack.RootPath, "--pack-value", "team=Blue", "--force");

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain(expected, StringComparison.Ordinal);
        workspace.FileExists("README.md").ShouldBeFalse();
    }

    [Theory]
    [InlineData("@@team@@", null, "--pack-value team=<value> is required: the team that owns the repository")]
    [InlineData("@@team@@", "team=Blue \"1\"", "must not have quotes")]
    [InlineData("@@team@@", "team", "--pack-value requires <name>=<value>")]
    [InlineData("@@other@@", "team=Blue", "unknown variable @@other@@")]
    public async Task A_missing_or_unusable_value_is_refused(string template, string? value, string expected)
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest);
        pack.WriteFile("owners.txt", template);
        string[] option = value is null ? [] : ["--pack-value", value];

        // Act
        var creation = await Run(workspace, ["--feature", "readme", "--pack", pack.RootPath, .. option, "--force"]);

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain(expected, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_link_in_a_pack_is_refused()
    {
        // Arrange
        using var pack = new TemporaryRepoConfigWorkspace();
        using var workspace = new TemporaryRepoConfigWorkspace();
        pack.WriteFile("repo-pack.json", Manifest);
        workspace.WriteFile("private.txt", "private");
        File.CreateSymbolicLink(Path.Combine(pack.RootPath, "owners.txt"), Path.Combine(workspace.RootPath, "private.txt"));

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--pack", pack.RootPath, "--pack-value", "team=Blue", "--force");

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain("Symbolic links are not followed", StringComparison.Ordinal);
    }
}
