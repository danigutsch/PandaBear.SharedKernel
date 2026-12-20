using SharedKernel.Processes;
using SharedKernel.Terminal.Gui;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests the browser command when its standard streams are redirected.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class BrowseCommandTests
{
    [Fact]
    public async Task Redirected_browse_prints_public_metadata_for_each_candidate_without_decrypting()
    {
        // Arrange
        using var repository = CreateRepository(TestRecipients.Config(1, TestRecipients.First));
        WriteFile(repository.Path, "archives/sample.age", "synthetic ciphertext");
        WriteFile(repository.Path, "secrets/app.sops.yaml", TestRecipients.Yaml([TestRecipients.Second]));
        WriteFile(repository.Path, "notes.txt", "ordinary text");

        // Act
        ToolRun run = await Run(repository.Path, "browse", "--root", repository.Path);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Success);
        run.Output.ShouldContain("archives/sample.age", StringComparison.Ordinal);
        run.Output.ShouldContain("Unavailable from a standalone age file", StringComparison.Ordinal);
        run.Output.ShouldContain("secrets/app.sops.yaml", StringComparison.Ordinal);
        run.Output.ShouldContain("Creation rule: ^secrets/", StringComparison.Ordinal);
        run.Output.ShouldContain("Rule recipient: " + TestRecipients.First, StringComparison.Ordinal);
        run.Output.ShouldContain("Reported recipient: " + TestRecipients.Second, StringComparison.Ordinal);
        run.Output.ShouldNotContain("synthetic ciphertext", StringComparison.Ordinal);
        run.Output.ShouldNotContain("notes.txt", StringComparison.Ordinal);
        run.Output.ShouldNotContain(TestRecipients.Encrypted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redirected_browse_reports_a_failed_inspection_and_keeps_listing()
    {
        // Arrange
        using var repository = CreateRepository(TestRecipients.Config(1, TestRecipients.First));
        WriteFile(repository.Path, "secrets/broken.sops.yaml", "synthetic invalid file");
        WriteFile(repository.Path, "secrets/valid.sops.json", TestRecipients.Json([TestRecipients.First]));

        // Act
        ToolRun run = await Run(repository.Path, "browse");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Output.ShouldContain("Inspection:", StringComparison.Ordinal);
        run.Output.ShouldContain("secrets/valid.sops.json", StringComparison.Ordinal);
        run.Output.ShouldContain(TestRecipients.First, StringComparison.Ordinal);
        run.Output.ShouldNotContain("synthetic invalid file", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redirected_browse_reports_an_empty_repository()
    {
        // Arrange
        using var repository = CreateRepository(null);

        // Act
        ToolRun run = await Run(repository.Path, "browse");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Success);
        run.Output.TrimEnd().ShouldBe("No encrypted files found.");
    }

    [Fact]
    public async Task Encrypted_file_without_a_matching_rule_still_shows_its_reported_labels()
    {
        // Arrange
        using var repository = CreateRepository(TestRecipients.Config(1, TestRecipients.First));
        WriteFile(repository.Path, "elsewhere/holder.sops.json", TestRecipients.Json([TestRecipients.Second]));

        // Act
        ToolRun run = await Run(repository.Path, "browse");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Success);
        run.Output.ShouldContain("Creation rule: No matching rule", StringComparison.Ordinal);
        run.Output.ShouldContain("Reported recipient: " + TestRecipients.Second, StringComparison.Ordinal);
        run.Output.ShouldNotContain("Rule recipient:", StringComparison.Ordinal);
        run.Output.ShouldContain(TerminalText.Mask, StringComparison.Ordinal);
        run.Output.ShouldNotContain(TestRecipients.Encrypted, StringComparison.Ordinal);
    }
}
