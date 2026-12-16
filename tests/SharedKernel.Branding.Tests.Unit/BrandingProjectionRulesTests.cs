using SharedKernel.Branding.IntegrationEvents;
using SharedKernel.Branding.Projection;
using SharedKernel.Testing;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Tests that the projection rules order Branding revisions.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.ProjectionCapability)]
public sealed class BrandingProjectionRulesTests
{
    [Fact]
    public void Decide_applies_the_first_revision()
    {
        // Arrange
        var incoming = BrandingEventFactory.Event(1);

        // Act
        var decision = BrandingProjectionRules.Decide(null, incoming);

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.Apply);
    }

    [Fact]
    public void Decide_applies_a_newer_revision_of_the_same_epoch()
    {
        // Arrange
        var current = BrandingProjectionState.From(BrandingEventFactory.Event(1));

        // Act
        var decision = BrandingProjectionRules.Decide(current, BrandingEventFactory.Event(2, brandName: "Other"));

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.Apply);
    }

    [Fact]
    public void Decide_reports_a_revision_conflict_for_the_same_revision_with_other_values()
    {
        // Arrange
        var current = BrandingProjectionState.From(BrandingEventFactory.Event(1));

        // Act
        var decision = BrandingProjectionRules.Decide(current, BrandingEventFactory.Event(1, brandName: "Other"));

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.RevisionConflict);
    }

    [Fact]
    public void Decide_acknowledges_the_same_revision_with_the_same_values()
    {
        // Arrange
        var current = BrandingProjectionState.From(BrandingEventFactory.Event(3));

        // Act
        var decision = BrandingProjectionRules.Decide(current, BrandingEventFactory.Event(3));

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.AlreadyApplied);
    }

    [Fact]
    public void Decide_reports_stale_for_an_older_revision()
    {
        // Arrange
        var current = BrandingProjectionState.From(BrandingEventFactory.Event(5));

        // Act
        var decision = BrandingProjectionRules.Decide(current, BrandingEventFactory.Event(4));

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.Stale);
    }

    [Fact]
    public void Decide_reports_an_epoch_mismatch_for_another_lineage()
    {
        // Arrange
        var current = BrandingProjectionState.From(BrandingEventFactory.Event(1));

        // Act
        var decision = BrandingProjectionRules.Decide(current, BrandingEventFactory.Event(9, epoch: Guid.CreateVersion7()));

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.EpochMismatch);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Decide_rejects_a_non_positive_revision(long revision)
    {
        // Arrange
        var incoming = BrandingEventFactory.Event(revision);

        // Act
        var decision = BrandingProjectionRules.Decide(null, incoming);

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.InvalidEnvelope);
    }

    [Fact]
    public void Decide_rejects_an_empty_epoch()
    {
        // Arrange
        var incoming = BrandingEventFactory.Event(1, epoch: Guid.Empty);

        // Act
        var decision = BrandingProjectionRules.Decide(null, incoming);

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.InvalidEnvelope);
    }

    [Fact]
    public void HasValidLogo_accepts_a_matching_logo_and_no_logo()
    {
        // Arrange
        var withLogo = BrandingEventFactory.Event(1, logo: BrandingEventFactory.Logo());
        var withoutLogo = BrandingEventFactory.Event(1);

        // Act
        var results = (BrandingProjectionRules.HasValidLogo(withLogo), BrandingProjectionRules.HasValidLogo(withoutLogo));

        // Assert
        results.ShouldBe((true, true));
    }

    [Fact]
    public void HasValidLogo_rejects_a_partial_a_foreign_type_and_a_hash_mismatch()
    {
        // Arrange
        var logo = BrandingEventFactory.Logo();
        var valid = BrandingEventFactory.Event(1, logo: logo);
        var partial = valid with { LogoContent = null };
        var wrongType = valid with { LogoContentType = "image/png" };
        var mismatch = valid with { LogoSha256 = new string('a', 64) };
        var oversize = valid with { LogoContent = new byte[BrandingEventLimits.MaxLogoBytes + 1] };

        // Act
        var results = new[] { partial, wrongType, mismatch, oversize }.Select(BrandingProjectionRules.HasValidLogo).ToArray();

        // Assert
        results.ShouldBe([false, false, false, false]);
    }

    [Fact]
    public void Decide_reports_an_invalid_logo()
    {
        // Arrange
        var incoming = BrandingEventFactory.Event(1, logo: BrandingEventFactory.Logo()) with { LogoSha256 = new string('b', 64) };

        // Act
        var decision = BrandingProjectionRules.Decide(null, incoming);

        // Assert
        decision.ShouldBe(BrandingProjectionDecision.InvalidLogo);
    }
}
