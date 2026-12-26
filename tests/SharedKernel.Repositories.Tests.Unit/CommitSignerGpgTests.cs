using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests signing with a GPG key.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class CommitSignerGpgTests
{
    [UnixFact]
    public async Task A_signed_branch_needs_no_change_when_the_key_is_selected_by_its_address()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.UseGpg();
        var first = await repository.SignBranch(apply: true);
        first.ShouldSucceedQuietly();
        var signed = await repository.Id("HEAD");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        first.Output.ShouldContain($"\nkey: {FakeGpg.Primary}\n", StringComparison.Ordinal);
        run.ShouldSucceedQuietly();
        var head = await repository.Id("HEAD");
        head.ShouldBe(signed);
    }

    [UnixFact]
    public async Task A_saved_commit_of_another_trusted_key_is_signed_again()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var gpg = await repository.UseGpg();
        await repository.RefuseRewrites();
        var refused = await repository.SignBranch(apply: true);
        refused.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        gpg.SignWith(FakeGpg.OtherPrimary);
        var planted = await repository.PlantCandidate();
        gpg.SignWith(FakeGpg.Primary);
        await repository.AcceptRewrites();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        var tip = await repository.OriginTip();
        tip.ShouldNotBe(planted);
        var primary = await repository.Git("log", "-1", "--format=%GP", tip);
        primary.ShouldBe(FakeGpg.Primary);
    }

    [UnixFact]
    public async Task A_signature_of_another_key_than_the_selected_one_is_not_published()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var gpg = await repository.UseGpg();
        gpg.SignWith(FakeGpg.OtherPrimary);

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "does not match the configured signing key");
        await repository.ShouldHaveUnchangedTopic();
    }

    [UnixTheory]
    [InlineData("TRUST_ULTIMATE", null, ToolExitCodes.Success)]
    [InlineData("TRUST_FULLY", null, ToolExitCodes.Success)]
    [InlineData("TRUST_MARGINAL", null, ToolExitCodes.Success)]
    [InlineData("TRUST_UNDEFINED", null, ToolExitCodes.Failed)]
    [InlineData("TRUST_NEVER", null, ToolExitCodes.Failed)]
    [InlineData("TRUST_UNDEFINED", "undefined", ToolExitCodes.Failed)]
    [InlineData("TRUST_FULLY", "ultimate", ToolExitCodes.Failed)]
    public async Task A_good_signature_counts_only_when_its_key_is_certified(string trust, string? minimum, int expected)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var gpg = await repository.UseGpg();
        await repository.Git("commit", "--quiet", "--allow-empty", "-S", "-m", "signed");
        gpg.Trust(trust);
        if (minimum is not null)
        {
            await repository.Configure("gpg.minTrustLevel", minimum);
        }

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(expected, run.Error);
    }

    [UnixFact]
    public async Task A_new_signature_of_an_uncertified_key_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var original = await repository.Id("HEAD");
        var gpg = await repository.UseGpg();
        gpg.Trust("TRUST_UNDEFINED");

        // Act
        var run = await repository.SignHead(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "trust check");
        await repository.ShouldStillBeAt(original);
    }

    [UnixTheory]
    [InlineData]
    [InlineData(FakeGpg.Primary, FakeGpg.OtherPrimary)]
    public async Task A_name_that_selects_not_exactly_one_key_is_refused(params string[] keys)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var gpg = await repository.UseGpg();
        gpg.List(keys);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "full fingerprint");
    }

    [UnixFact]
    public async Task A_key_of_another_format_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Configure("gpg.format", "x509");

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "gpg.format");
    }
}
