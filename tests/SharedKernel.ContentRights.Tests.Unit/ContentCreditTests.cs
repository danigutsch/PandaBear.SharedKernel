using SharedKernel.Results;

namespace SharedKernel.ContentRights.Tests.Unit;

/// <summary>Tests the review workflow of one content credit: record, approve, publish and withdraw.</summary>
[Trait(Testing.TestTraitNames.ScopeName, "unit")]
[Trait(Testing.TestTraitNames.CapabilityName, "ContentRights")]
public sealed class ContentCreditTests
{
    private static readonly Guid SubjectId = Guid.Parse("c3a1f7d2-0b7e-4c87-9a3e-5d2f6b8e1a40");

    [Fact]
    public void Record_starts_a_private_credit_with_trimmed_fields()
    {
        // Arrange
        var fields = ContentCreditTestFields.Valid() with { CreatorName = "  Ana   Souza ", WorkTitle = "  " };

        // Act
        var credit = ContentCredit.Record(SubjectId, fields).ShouldBeSuccess();

        // Assert
        credit.SubjectId.ShouldBe(SubjectId);
        credit.CreatorName.ShouldBe("Ana Souza");
        credit.WorkTitle.ShouldBeNull("a blank title is not a title");
        credit.Status.ShouldBe(ContentCreditStatus.Recorded);
        credit.IsPublished.ShouldBeFalse();
        credit.GetPublicCredit().ShouldBeNull("a credit is private until it is published");
    }

    [Fact]
    public void A_credit_moves_through_approval_and_publication_and_then_shows_publicly()
    {
        // Arrange
        var credit = ContentCredit.Record(SubjectId, ContentCreditTestFields.Valid()).ShouldBeSuccess();

        // Act
        var approved = credit.Approve();
        var published = credit.Publish();
        var publicCredit = credit.GetPublicCredit();

        // Assert
        approved.ShouldBeSuccess();
        published.ShouldBeSuccess();
        credit.Status.ShouldBe(ContentCreditStatus.Published);
        publicCredit.ShouldNotBeNull().Parties.ShouldHaveSingleItem().Name.ShouldBe("Ana Souza");
    }

    [Fact]
    public void A_credit_is_published_only_after_approval_and_approved_only_once()
    {
        // Arrange
        var credit = ContentCredit.Record(SubjectId, ContentCreditTestFields.Valid()).ShouldBeSuccess();

        // Act
        var publishFirst = credit.Publish();
        credit.Approve().ShouldBeSuccess();
        var approveAgain = credit.Approve();

        // Assert
        publishFirst.ShouldBeFailure(ResultStatus.Conflict, "content_credit_not_approved");
        approveAgain.ShouldBeFailure(ResultStatus.Conflict, "content_credit_not_awaiting_approval");
    }

    [Fact]
    public void Withdraw_hides_the_credit_and_cannot_repeat()
    {
        // Arrange
        var credit = ContentCredit.Record(SubjectId, ContentCreditTestFields.Valid()).ShouldBeSuccess();
        credit.Approve().ShouldBeSuccess();
        credit.Publish().ShouldBeSuccess();

        // Act
        var withdrawn = credit.Withdraw();
        var again = credit.Withdraw();

        // Assert
        withdrawn.ShouldBeSuccess();
        credit.GetPublicCredit().ShouldBeNull("a withdrawn credit is not public");
        again.ShouldBeFailure(ResultStatus.Conflict, "content_credit_withdrawn");
    }

    [Fact]
    public void Revise_returns_a_published_credit_to_review()
    {
        // Arrange
        var credit = ContentCredit.Record(SubjectId, ContentCreditTestFields.Valid()).ShouldBeSuccess();
        credit.Approve().ShouldBeSuccess();
        credit.Publish().ShouldBeSuccess();

        // Act
        var revised = credit.Revise(ContentCreditTestFields.Valid() with { CreatorName = "Bruno Lima" });

        // Assert
        revised.ShouldBeSuccess();
        credit.CreatorName.ShouldBe("Bruno Lima");
        credit.Status.ShouldBe(ContentCreditStatus.Recorded);
        credit.GetPublicCredit().ShouldBeNull("a changed credit needs review again");
    }

    [Fact]
    public void Invalid_fields_are_rejected_by_field_name_when_recording_and_revising()
    {
        // Arrange
        var credit = ContentCredit.Record(SubjectId, ContentCreditTestFields.Valid()).ShouldBeSuccess();
        var invalid = ContentCreditTestFields.Valid() with
        {
            CreatorName = new string('x', ContentCredit.MaxTextLength + 1),
            WorkTitle = new string('y', ContentCredit.MaxTextLength + 1),
            CreatorKind = (ContentCreditEntityKind)99,
        };

        // Act
        var recorded = ContentCredit.Record(SubjectId, invalid);
        var revised = credit.Revise(invalid);

        // Assert
        var recordedErrors = recorded.ErrorDetails.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull();
        recordedErrors.Keys.Order().ToArray().ShouldBe(["CreatorKind", "CreatorName", "WorkTitle"]);
        revised.IsFailure.ShouldBeTrue();
        credit.CreatorName.ShouldBe("Ana Souza", "a rejected revision changes nothing");
    }

    [Fact]
    public void Record_rejects_a_blank_name_and_a_license_URL_that_names_another_license()
    {
        // Arrange
        var blank = ContentCreditTestFields.Valid() with { CreatorName = " " };
        var mismatched = ContentCreditTestFields.Valid() with
        {
            LicenseTermsUrl = WebUrl.Create("https://creativecommons.org/licenses/by-sa/4.0/").ShouldBeSuccess(),
        };

        // Act
        var blankResult = ContentCredit.Record(SubjectId, blank);
        var mismatchedResult = ContentCredit.Record(SubjectId, mismatched);

        // Assert
        blankResult.ErrorDetails.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull().ContainsKey("CreatorName").ShouldBeTrue("the name is required");
        mismatchedResult.IsFailure.ShouldBeTrue("the terms URL must belong to the declared license");
    }

    [Fact]
    public void Record_requires_a_subject_and_fields()
    {
        // Arrange
        Func<object?> withoutSubject = () => ContentCredit.Record(Guid.Empty, ContentCreditTestFields.Valid());
        Func<object?> withoutFields = () => ContentCredit.Record(SubjectId, null!);
        var credit = ContentCredit.Record(SubjectId, ContentCreditTestFields.Valid()).ShouldBeSuccess();
        Func<object?> reviseWithoutFields = () => credit.Revise(null!);

        // Act, Assert
        withoutSubject.ShouldThrow<ArgumentException>().ParamName.ShouldBe("subjectId");
        withoutFields.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("fields");
        reviseWithoutFields.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("fields");
    }
}
