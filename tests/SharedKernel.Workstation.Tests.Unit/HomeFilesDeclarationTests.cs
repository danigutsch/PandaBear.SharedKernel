namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which <see cref="HomeFilesDeclaration"/> is refused before anything is read.</summary>
[Trait(TestTraitNames.CapabilityName, "HomeFiles")]
public sealed class HomeFilesDeclarationTests
{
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
    [InlineData("home", "variables must not declare home")]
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
}
