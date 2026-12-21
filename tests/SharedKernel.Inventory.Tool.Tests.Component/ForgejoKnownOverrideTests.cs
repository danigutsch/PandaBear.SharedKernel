namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact refusals of the acknowledged override list and what a valid entry carries.</summary>
public sealed class ForgejoKnownOverrideTests
{
    [Fact]
    public void A_valid_entry_keeps_its_repository_pull_reason_and_merge_time()
    {
        // Act
        var entries = ForgejoKnownOverride.Read(SecretsDocValueSamples.Entry("- {repo: owner/name, pull: 7, reason: audited by hand, mergedAt: '2026-05-01T10:00:00Z'}"));

        // Assert
        var entry = entries.ShouldHaveSingleItem();
        entry.Repository.ShouldBe("owner/name");
        entry.Pull.ShouldBe(7);
        entry.Reason.ShouldBe("audited by hand");
        entry.MergedAt.ShouldBe(new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void An_entry_without_a_merge_time_has_none()
    {
        // Act
        var entries = ForgejoKnownOverride.Read(SecretsDocValueSamples.Entry("- {repo: owner/name, pull: 7, reason: audited by hand}"));

        // Assert
        entries.ShouldHaveSingleItem().MergedAt.ShouldBeNull();
    }

    [Theory]
    [InlineData("- {repo: owner/name, pull: 0, reason: r}", "A known override needs a pull request number.")]
    [InlineData("- {repo: owner/name, pull: 7, reason: r, mergedAt: yesterday}", "A known override's mergedAt is not a timestamp.")]
    [InlineData("- {repo: owner/name, pull: 7, reason: ' padded'}", "A known override's reason is invalid.")]
    [InlineData("- {repo: noslash, pull: 7, reason: r}", "A repository must be owner/name.")]
    [InlineData("- {repo: owner/name, pull: 7, reason: r}\n- {repo: owner/name, pull: 7, reason: other}", "A known override is listed twice.")]
    public void An_invalid_list_is_refused_with_the_exact_message(string yaml, string message)
    {
        // Act
        Action read = () => ForgejoKnownOverride.Read(SecretsDocValueSamples.Entry(yaml));

        // Assert
        read.ShouldThrow<FormatException>().Message.ShouldBe(message);
    }

    [Fact]
    public void The_same_pull_in_two_repositories_is_not_a_duplicate()
    {
        // Act
        var entries = ForgejoKnownOverride.Read(SecretsDocValueSamples.Entry("- {repo: owner/one, pull: 7, reason: r}\n- {repo: owner/two, pull: 7, reason: r}"));

        // Assert
        entries.Count.ShouldBe(2);
    }
}
