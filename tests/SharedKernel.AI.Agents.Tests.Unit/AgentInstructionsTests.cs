using SharedKernel.Testing;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks how the instructions of a repository are read.</summary>
public sealed class AgentInstructionsTests
{
    [Fact]
    public async Task Every_file_is_included_from_the_root_down_with_its_directory()
    {
        // Arrange
        using var files = new TestFiles().Add("src/app/AGENTS.md", "Deep.\n").Add("AGENTS.md", "Root.\n").Add("integration-tests/AGENTS.md", "Tests.").Add("bin/AGENTS.md", "No.").Add("CLAUDE.md", "No.");

        // Act
        var text = await AgentInstructions.Read(files.Root, TestContext.Current.CancellationToken);

        // Assert
        text.ShouldBe("""
            # AGENTS.md (applies to all files)

            Root.

            # integration-tests/AGENTS.md (applies to files below integration-tests/)

            Tests.

            # src/app/AGENTS.md (applies to files below src/app/)

            Deep.
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task A_repository_without_instructions_has_an_empty_text()
    {
        // Arrange
        using var files = new TestFiles().Add("README.md", "");

        // Act
        var text = await AgentInstructions.Read(files.Root, TestContext.Current.CancellationToken);

        // Assert
        text.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_is_too_long_is_named_instead_of_cut()
    {
        // Arrange
        using var files = new TestFiles().Add("AGENTS.md", new string('x', 70_000)).Add("src/AGENTS.md", "Short.");

        // Act
        var text = await AgentInstructions.Read(files.Root, TestContext.Current.CancellationToken);

        // Assert
        text.ShouldStartWith("# AGENTS.md (applies to all files)\n\nThis file is too long to include. Read it before you change files it applies to.\n", StringComparison.Ordinal);
        text.ShouldEndWith("Short.", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_link_is_not_followed()
    {
        // Arrange
        using var files = new TestFiles().Add("../secret.txt", "secret");
        File.CreateSymbolicLink(files.At("AGENTS.md"), files.At("../secret.txt"));

        // Act
        var text = await AgentInstructions.Read(files.Root, TestContext.Current.CancellationToken);

        // Assert
        text.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_limit_holds_for_all_files_together()
    {
        // Arrange
        using var files = new TestFiles().Add("AGENTS.md", new string('x', 40_000)).Add("a/AGENTS.md", new string('y', 40_000)).Add("b/AGENTS.md", "Short.");

        // Act
        var text = await AgentInstructions.Read(files.Root, TestContext.Current.CancellationToken);

        // Assert
        text.ShouldNotContain("yy", StringComparison.Ordinal);
        text.ShouldContain("This file is too long to include.", StringComparison.Ordinal);
        text.ShouldEndWith("Short.", StringComparison.Ordinal);
    }
}
