namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which <see cref="HomeFilesDeclaration"/> is refused before anything is read.</summary>
[Trait(TestTraitNames.CapabilityName, "HomeFiles")]
public sealed class HomeFilesDeclarationTests
{
    private const string ScriptRule =
        "files of the kind powershell-profile must have a target that ends with .ps1 and is not below a directory named Documents, which Windows can redirect.";

    [Theory]
    [InlineData("../outside", "target", "managed", false, null, "files[0].source must be a path")]
    [InlineData("source", "../outside", "managed", false, null, "files[0].target must be a path")]
    [InlineData("source", "/etc/example", "managed", false, null, "files[0].target must be a path")]
    [InlineData("source", "a/../../outside", "managed", false, null, "files[0].target must be a path")]
    [InlineData("source", "target\n", "managed", false, null, "files[0].target must be a path")]
    [InlineData("source", "target", "", false, null, "files[0].kind must be the name")]
    [InlineData("source", "target", "private", true, null, "files[0].executable is only possible")]
    [InlineData("source", "target", "managed", false, "a/b", "files[0].alias must be one file name.")]
    [InlineData("source", ".ssh/config", "managed", false, null, "files names the target .ssh/config, which belongs")]
    [InlineData("source", ".ssh/Authorized_Keys2", "example-kind", false, null, "files names the target .ssh/Authorized_Keys2, which belongs")]
    [InlineData("source", ".ssh", "line", false, null, "files names the target .ssh, which belongs")]
    [InlineData("source", ".ssh/own", "managed", false, "authorized_keys", "files names the target .ssh/authorized_keys, which belongs")]
    [InlineData("source", "target", "managed", false, "target", "files names the target target more than once")]
    public void A_file_that_is_not_usable_is_refused(string source, string target, string kind, bool isExecutable, string? alias, string expected)
    {
        // Arrange
        HomeFilesDeclaration declaration = new([new HomeFile(source, target, kind, isExecutable, alias)]);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldNotBeNull().ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "tool", "/opt/tool", "linkDirectory is missing.")]
    [InlineData("../bin", "tool", "/opt/tool", "linkDirectory must be a path")]
    [InlineData(".ssh", "config", "/opt/tool", "files names the target .ssh/config, which belongs")]
    [InlineData("bin", "a/b", "/opt/tool", "links[0].name must be one file name.")]
    [InlineData("bin", "tool", "../outside", "links[0].target must be an absolute path")]
    [InlineData("bin", "tool", "/opt/../etc", "links[0].target must be an absolute path")]
    [InlineData("bin", "tool", "tool", "links[0].target must not be the link itself.")]
    public void A_link_that_is_not_usable_is_refused(string? directory, string name, string target, string expected)
    {
        // Arrange
        HomeFilesDeclaration declaration = new([], linkDirectory: directory, links: [new HomeLink(name, target)]);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldNotBeNull().ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("recovery", "a", null, null, null, null, "git.recovery must be a directory name that starts with .")]
    [InlineData("..", "a", null, null, null, null, "git.recovery must be a directory name that starts with .")]
    [InlineData(".recovery", "a b", null, null, null, null, "git.defaults must be a path below the home directory")]
    [InlineData(".recovery", "../a", null, null, null, null, "git.defaults must be a path below the home directory")]
    [InlineData(".recovery", "a", "a", null, null, null, "git.identity must be a path below the home directory")]
    [InlineData(".recovery", "a", "b", "http://git.example.invalid", "c", null, "git.credentials[0].address must be https://")]
    [InlineData(".recovery", "a", "b", "https://git.example.invalid/", "c", null, "git.credentials[0].address must be https://")]
    [InlineData(".recovery", "a", "b", "https://one@git.example.invalid", "c", null, "git.credentials[0].address must be https://")]
    [InlineData(".recovery", "a", "b", "https://Git.example.invalid", "c", null, "git.credentials[0].address must be https://")]
    [InlineData(".recovery", "a", "b", "https://git.example.invalid", "c\"", null, "git.credentials[0].helper must be a path below the home directory")]
    [InlineData(".recovery", "a", "b", "https://git.example.invalid", "reset", null, "git.credentials[0].reset must be a path below the home directory")]
    [InlineData(".recovery", "a", "b", null, null, "/etc/key.pub", "git.signingKeys[0] must be a path that starts with ~/")]
    [InlineData(".recovery", "a", "b", null, null, "~/../key.pub", "git.signingKeys[0] must be a path that starts with ~/")]
    public void Git_settings_that_are_not_usable_are_refused(
        string recovery, string? defaults, string? identity, string? address, string? helper, string? key, string expected)
    {
        // Arrange
        GitCredentialDeclaration[]? credential = address is null ? null : [new GitCredentialDeclaration(address, helper!, "reset")];
        HomeFilesDeclaration declaration = new([], git: new GitDeclaration(recovery, defaults, identity, credential, key is null ? null : [key]));

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldNotBeNull().ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git-home", ".config/git/config", null, null, "files[0] of the kind git-home needs the property git.")]
    [InlineData("git-home", ".gitconfig", "defaults", "identity", "files[0] of the kind git-home must have the target .config/git/config.")]
    [InlineData("git-home", ".config/git/config", null, "identity", "files[0] of the kind git-home needs git.defaults and git.identity.")]
    [InlineData("git-home", ".config/git/config", "defaults", null, "files[0] of the kind git-home needs git.defaults and git.identity.")]
    [InlineData("git-home", ".config/git/config", "defaults", "identity", "files[0] of the kind git-home includes defaults, which no file installs.")]
    [InlineData("git-credential", "helper", "defaults", "identity", "files[0] of the kind git-credential must have the target of the helper of an entry of git.credentials.")]
    public void A_git_file_without_what_its_kind_needs_is_refused(string kind, string target, string? defaults, string? identity, string expected)
    {
        // Arrange
        var git = defaults is null && identity is null ? null : new GitDeclaration(".recovery", defaults, identity);
        HomeFilesDeclaration declaration = new([new HomeFile("source", target, kind)], git: git);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void The_kept_versions_have_a_limit(int kept, bool isValid)
    {
        // Arrange
        HomeFilesDeclaration declaration = new([], git: new GitDeclaration(".recovery", keptVersions: kept));

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldBe(isValid ? null : "git.keptVersions must be from 1 to 1000.");
    }

    [Theory]
    [InlineData(ScriptRule, ".config/example/profile")]
    [InlineData(ScriptRule, "Documents/example/profile.ps1")]
    [InlineData(ScriptRule, "example/documents/profile.ps1")]
    [InlineData("files must have at most one file of the kind powershell-profile.", "a/profile.ps1", "b/profile.ps1")]
    [InlineData(null, ".config/example/profile.ps1")]
    public void A_script_of_the_profile_is_one_file_outside_the_documents(string? expected, params string[] targets)
    {
        // Arrange
        HomeFilesDeclaration declaration = new([.. targets.Select(static target => new HomeFile("source", target, "powershell-profile"))]);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldBe(expected);
    }

    [Theory]
    [InlineData("home", "variables must not declare home")]
    [InlineData("runtimeDirectory", "variables must not declare runtimeDirectory")]
    [InlineData("1st", "variables must have names")]
    [InlineData("a}} {{b", "variables must have names")]
    public void A_variable_with_another_name_is_refused(string name, string expected)
    {
        // Arrange
        HomeFilesDeclaration declaration = new([], new Dictionary<string, string> { [name] = "value" });

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldNotBeNull().ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_entries_and_values_are_refused()
    {
        // Arrange
        HomeFilesDeclaration[] declarations =
        [
            new([null!]),
            new([], linkDirectory: "bin", links: [null!]),
            new([], new Dictionary<string, string> { ["name"] = null! }),
        ];

        // Act
        var problems = declarations.Select(static declaration => declaration.Problem);

        // Assert
        problems.ShouldBe(["files[0].target is missing.", "links[0].name is missing.", "variables has no value for name."]);
    }

    [Fact]
    public void A_target_cannot_be_the_directory_of_another_one()
    {
        // Arrange
        HomeFilesDeclaration declaration = new([new HomeFile("source", "a/b", "managed"), new HomeFile("source", "a/b/c/d", "managed")]);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldBe("files names a/b as a target and as the directory of a/b/c/d.");
    }

    [Theory]
    [InlineData("https://git.example.invalid", "c", "d", "git.credentials names https://git.example.invalid more than once.")]
    [InlineData("https://forge.example.invalid", "a", "d", "git.credentials[1] must have a helper and a reset that no other entry has.")]
    [InlineData("https://forge.example.invalid", "c", "b", "git.credentials[1] must have a helper and a reset that no other entry has.")]
    [InlineData("https://forge.example.invalid", "b", "c", "git.credentials[1] must have a helper and a reset that no other entry has.")]
    public void Two_credential_helpers_need_addresses_and_files_of_their_own(string address, string helper, string reset, string expected)
    {
        // Arrange
        HomeFilesDeclaration declaration = new(
            [],
            git: new GitDeclaration(".recovery", credentials: [new GitCredentialDeclaration("https://git.example.invalid", "a", "b"), new GitCredentialDeclaration(address, helper, reset)]));

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldBe(expected);
    }
}
