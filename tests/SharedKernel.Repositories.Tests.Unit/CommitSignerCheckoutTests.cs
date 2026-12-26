using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that every step works on the repository that was checked, whichever layout it has.</summary>
public sealed class CommitSignerCheckoutTests
{
    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("nested", false)]
    [InlineData("nested", true)]
    [InlineData("topic checkout/nested", false)]
    [InlineData("topic checkout/nested", true)]
    public async Task A_second_repository_that_the_configured_working_tree_leads_to_starts_no_program(string directory, bool apply)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var signed = await repository.SignBranch(apply: true);
        signed.ShouldSucceed();
        var head = await repository.Id("HEAD");
        var marker = await repository.PlantNestedRepository(repository.At(directory));

        // Act
        await repository.SignHead(apply);
        await repository.SignBranch(apply);

        // Assert
        marker.ShouldNotExistAsFile();
        var tip = await repository.OriginTip();
        tip.ShouldBe(head);
        await repository.ShouldStillBeAt(head);
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_repository_around_the_checkout_starts_no_program(bool apply)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Git("commit", "--quiet", "--allow-empty", "-S", "-m", "signed");
        var inner = repository.At("outer/inner");
        await repository.Git("clone", "--quiet", repository.Checkout, inner);
        var marker = await repository.PlantNestedRepository(repository.At("outer"), inner);

        // Act
        var run = await repository.SignHead(apply, directory: inner);

        // Assert
        marker.ShouldNotExistAsFile();
        run.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task A_linked_worktree_is_signed()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var linked = repository.At("linked checkout");
        await repository.Git("worktree", "add", "--quiet", "-b", "linked", linked);
        var topic = await repository.Id("HEAD");

        // Act
        var run = await repository.SignHead(apply: true, directory: linked);

        // Assert
        run.ShouldSucceedQuietly();
        await repository.Git("verify-commit", "linked");
        var current = await repository.Id("topic");
        current.ShouldBe(topic, "The branch of the main checkout stays as it is.");
    }

    [Fact]
    public async Task A_submodule_is_signed()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("-c", "protocol.file.allow=always", "submodule", "--quiet", "add", "-b", "topic", repository.Origin, "module");
        var module = Path.Join(repository.Checkout, "module");
        var original = await repository.Id("HEAD");

        // Act
        var run = await repository.SignHead(apply: true, directory: module);

        // Assert
        run.ShouldSucceedQuietly();
        await repository.Git("-C", module, "verify-commit", "HEAD");
        await repository.ShouldStillBeAt(original);
    }

    [Fact]
    public async Task A_directory_below_the_top_of_the_checkout_is_enough()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var below = Directory.CreateDirectory(Path.Join(repository.Checkout, "first", "second")).FullName;

        // Act
        var run = await repository.SignHead(apply: true, directory: below);

        // Assert
        run.ShouldSucceedQuietly();
        await repository.Git("verify-commit", "HEAD");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("ssh-keygen", "topic checkout/.venv/bin", null)]
    [InlineData("git", "topic checkout/.venv/bin", null)]
    [InlineData("ssh-keygen", "topic checkout/.git/bin", null)]
    [InlineData("ssh-keygen", "topic checkout/.venv/bin", "linked")]
    [InlineData("git", "topic checkout/.venv/bin", "linked")]
    public async Task A_program_in_the_repository_never_starts(string program, string directory, string? link)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var entry = link is null ? null : repository.At(link);
        var marker = repository.PlantProgram(program, repository.At(directory), entry);
        if (entry is not null)
        {
            Directory.CreateSymbolicLink(entry, repository.At(directory));
        }

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        marker.ShouldNotExistAsFile();
        run.ShouldSucceedQuietly();
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("ssh-keygen")]
    [InlineData("git")]
    public async Task A_program_of_the_main_checkout_never_starts_in_a_linked_worktree(string program)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var linked = repository.At("linked checkout");
        await repository.Git("worktree", "add", "--quiet", "-b", "linked", linked);
        var marker = repository.PlantProgram(program, Path.Join(repository.Checkout, "bin"));

        // Act
        var run = await repository.SignHead(directory: linked);

        // Assert
        marker.ShouldNotExistAsFile();
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_outside_that_is_a_link_into_the_repository_never_starts()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var marker = repository.PlantProgram("planted", repository.Checkout, repository.At("programs"));
        Directory.CreateDirectory(repository.At("programs"));
        File.CreateSymbolicLink(repository.At("programs/ssh-keygen"), Path.Join(repository.Checkout, "planted"));

        // Act
        var run = await repository.SignHead();

        // Assert
        marker.ShouldNotExistAsFile();
        run.ShouldFail(ToolExitCodes.NoResult, "ssh-keygen");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task An_empty_search_path_starts_nothing()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        repository.Inherit("PATH", ":.:bin");

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "No absolute PATH directory");
    }
}
