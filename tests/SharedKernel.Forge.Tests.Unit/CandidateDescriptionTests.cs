namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards the title and the description of a candidate pull request.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class CandidateDescriptionTests
{
    [Fact]
    public void The_description_repeats_the_closing_references_of_the_members_once()
    {
        // Arrange
        QueuedPullRequest[] members =
        [
            Rows.Row(4) with { Body = "Closes #10\nmentions #11" },
            Rows.Row(5) with { Title = "fix: thing (fixes other/repo#3)", Body = "closes: #10" },
        ];

        // Act
        var body = CandidateDescription.Body("main", members);

        // Assert
        body.ShouldContain("- #4 feat: change 4\n", StringComparison.Ordinal);
        body.ShouldEndWith("## Closes\n\nCloses #10\nCloses other/repo#3\n", "a member is closed and not merged, so its own keywords never fire, and a mention closes nothing");
    }

    [Fact]
    public void The_branch_and_the_title_name_the_members()
    {
        // Arrange
        QueuedPullRequest[] members = [Rows.Row(4), Rows.Row(12)];

        // Act
        var branch = CandidateDescription.Branch("train/candidate-", members);
        var title = CandidateDescription.Title(members);

        // Assert
        branch.ShouldBe("train/candidate-4-12");
        title.ShouldBe("chore(ci): merge-train candidate for #4 #12");
    }
}
