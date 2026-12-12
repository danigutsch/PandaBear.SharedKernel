using static SharedKernel.DocumentWorkflow.Tests.Unit.DocumentWorkflowTestHost;

namespace SharedKernel.DocumentWorkflow.Tests.Unit;

/// <summary>Verifies the structure rules of document content and the overrides it carries between revisions.</summary>
public sealed class DocumentContentTests
{
    private static readonly DocumentContentField Field = new("summary", "Summary", "Ready", DocumentPrivacyClassification.Public, true);

    [Fact]
    public void A_section_accepts_only_complete_fields()
    {
        // Arrange
        DocumentContentField?[] incomplete =
        [
            null,
            Field with { Id = " " },
            Field with { Label = "" },
            Field with { Value = null! },
            Field with { PrivacyClassification = DocumentPrivacyClassification.None },
            Field with { PrivacyClassification = (DocumentPrivacyClassification)99 },
            Field with { IsEditable = false, StaffOverride = "Edited" },
        ];

        // Act
        var attempts = incomplete.Select(field => (Action)(() => _ = new DocumentContentSection("Build", [Field, field!]))).ToArray();
        Action withoutFields = () => _ = new DocumentContentSection("Build", []);
        var valid = new DocumentContentSection("Build", [Field with { StaffOverride = "Edited" }]);

        // Assert
        attempts.ShouldAllSatisfy(attempt => attempt.ShouldThrow<ArgumentException>());
        withoutFields.ShouldThrow<ArgumentException>();
        valid.Fields.ShouldHaveSingleItem().RenderedValue.ShouldBe("Edited");
        valid.Fields[0].ToString().ShouldNotContain("Edited", StringComparison.Ordinal);
    }

    [Fact]
    public void Content_requires_sections_and_document_wide_field_identifiers()
    {
        // Arrange
        var section = new DocumentContentSection("Build", [Field]);
        var sameIdentifier = new DocumentContentSection("Terms", [Field with { Label = "Terms" }]);

        // Act
        Action empty = () => _ = new DocumentContent("en", "Release note", [], null);
        Action missingSection = () => _ = new DocumentContent("en", "Release note", [section, null!], null);
        Action repeated = () => _ = new DocumentContent("en", "Release note", [section, sameIdentifier], null);

        // Assert
        empty.ShouldThrow<ArgumentException>();
        missingSection.ShouldThrow<ArgumentException>();
        repeated.ShouldThrow<ArgumentException>().Message.ShouldContain("unique", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("read-only")]
    [InlineData("changed")]
    public async Task An_override_is_dropped_when_its_field_is_no_longer_the_same_editable_value(string change)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await Generate(new ReleaseNoteConsumer(), ct);
        var revision = lineage.Revisions[0];
        lineage.EditField(revision.Id, "summary", "Edited", Context(minutes: 1)).ShouldBeSuccess();
        var generated = revision.Content.FindField("summary").ShouldNotBeNull() with { StaffOverride = null };
        var replacement = change switch
        {
            "removed" => generated with { Id = "overview" },
            "read-only" => generated with { IsEditable = false },
            "changed" => generated with { Value = "Generated again" },
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, null),
        };
        var content = new DocumentContent("en", "Release note", [new DocumentContentSection("Build results", [replacement])], null);

        // Act
        var regenerated = lineage.Regenerate(revision.Id, revision.Origin, content, DraftRetention, Context(minutes: 2)).ShouldBeSuccess();

        // Assert
        regenerated.Content.Sections[0].Fields.ShouldHaveSingleItem().ShouldBe(replacement);
        revision.Content.FindField("summary").ShouldNotBeNull().StaffOverride.ShouldBe("Edited");
    }
}
