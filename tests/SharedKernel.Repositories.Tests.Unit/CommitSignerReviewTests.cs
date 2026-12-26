using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that a run signs and publishes only what the preview showed.</summary>
public sealed class CommitSignerReviewTests
{
    [Fact]
    public async Task A_head_preview_names_everything_that_the_signature_covers()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var head = await repository.Id("HEAD");
        var tree = await repository.Id("HEAD^{tree}");
        var fingerprint = await repository.Fingerprint();

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain(
            $"\ncommit: {head}\ntree: {tree}\nparent: {head}\ncommitter: Operator <operator@example.invalid>\nkey: {fingerprint.Split(' ')[1]}\n",
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_branch_preview_names_everything_that_the_signature_covers_and_the_destination()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var head = await repository.Id("HEAD");
        var tree = await repository.Id("HEAD^{tree}");
        var parent = await repository.Id("main");
        var fingerprint = await repository.Fingerprint();

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain(
            $"\ncommit: {head}\ntree: {tree}\nparent: {parent}\npush address: {repository.Address}\ncommitter: Operator <operator@example.invalid>\nkey: {fingerprint.Split(' ')[1]}\n",
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_branch_that_changed_after_its_preview_is_not_signed()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var reviewed = await repository.Id("HEAD");
        var preview = await repository.SignBranch();
        await repository.AddCommit("fix: added after the review");
        var changed = await repository.Id("HEAD");

        // Act
        var run = await repository.SignBranch(apply: true, expectedHead: reviewed);

        // Assert
        preview.Output.ShouldContain($"\ncommit: {reviewed}\n", StringComparison.Ordinal);
        run.ShouldFail(ToolExitCodes.NoResult, "is not the reviewed commit");
        await repository.ShouldStillBeAt(changed);
        var tip = await repository.OriginTip();
        tip.ShouldBe(reviewed);
    }

    [Fact]
    public async Task A_head_that_changed_after_its_preview_is_not_signed()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var reviewed = await repository.Id("HEAD");
        await repository.AddCommit("fix: added after the review");
        var changed = await repository.Id("HEAD");

        // Act
        var run = await repository.SignHead(apply: true, expectedHead: reviewed);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "is not the reviewed commit");
        await repository.ShouldStillBeAt(changed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("HEAD")]
    public async Task Applying_needs_the_full_ID_of_the_reviewed_commit(string? expectedHead)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();

        // Act
        var head = await repository.SignHead(apply: true, expectedHead: expectedHead);
        var branch = await repository.SignBranch(apply: true, expectedHead: expectedHead);

        // Assert
        head.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        branch.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        await repository.ShouldHaveUnchangedTopic();
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData(false, "url.*.insteadof")]
    [InlineData(true, "rewrites the push address")]
    public async Task A_rewrite_of_the_address_that_appears_after_the_first_check_stops_the_push(bool global, string expected)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var original = await repository.Id("HEAD");
        repository.ConfigureDuringSignature(
            global ? repository.OperatorConfiguration : Path.Join(repository.Checkout, ".git", "config"),
            "[url \"ssh://git@other.example.invalid/\"]\n\tinsteadOf = ssh://git@example.invalid/\n");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, expected);
        var tip = await repository.OriginTip();
        tip.ShouldBe(original);
    }

    [Fact]
    public async Task Commits_that_a_grafts_file_hides_are_shown()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await File.WriteAllTextAsync(
            Path.Join(repository.Checkout, ".git", "info", "grafts"),
            await repository.Id("HEAD") + " " + await repository.Id("main") + "\n", TestContext.Current.CancellationToken);

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.Output.ShouldContain("feat: first topic change", StringComparison.Ordinal);
    }
}
