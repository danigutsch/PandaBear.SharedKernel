using SharedKernel.Branding.Projection;
using SharedKernel.Testing;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Tests that the applier keeps the projection current and fences it for recovery.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.ProjectionCapability)]
public sealed class BrandingProjectionApplierTests
{
    private readonly InMemoryBrandingProjectionStore store = new();
    private readonly BrandingProjectionApplier sut;

    /// <summary>Creates the BrandingProjectionApplierTests fixture.</summary>
    public BrandingProjectionApplierTests() => sut = new BrandingProjectionApplier(store, TimeProvider.System);

    [Fact]
    public async Task Apply_stores_a_new_revision_and_records_it_in_the_inbox()
    {
        // Arrange
        var incoming = BrandingEventFactory.Event(1, logo: BrandingEventFactory.Logo());

        // Act
        await sut.Apply(incoming, TestContext.Current.CancellationToken);

        // Assert
        store.State.ShouldBe(BrandingProjectionState.From(incoming));
        store.Entries.ShouldHaveSingleItem().Outcome.ShouldBe(BrandingInboxOutcome.Applied);
    }

    [Fact]
    public async Task Apply_ignores_a_redelivered_event()
    {
        // Arrange
        var incoming = BrandingEventFactory.Event(1);
        await sut.Apply(incoming, TestContext.Current.CancellationToken);

        // Act
        await sut.Apply(incoming, TestContext.Current.CancellationToken);

        // Assert
        store.Entries.Count.ShouldBe(1);
        store.Saves.ShouldBe(1);
    }

    [Fact]
    public async Task Apply_acknowledges_an_older_revision_without_changing_the_projection()
    {
        // Arrange
        await sut.Apply(BrandingEventFactory.Event(2), TestContext.Current.CancellationToken);

        // Act
        await sut.Apply(BrandingEventFactory.Event(1, brandName: "Older"), TestContext.Current.CancellationToken);

        // Assert
        store.State!.SourceRevision.ShouldBe(2);
        store.Entries[^1].Outcome.ShouldBe(BrandingInboxOutcome.Stale);
    }

    [Fact]
    public async Task Apply_records_a_deterministic_rejection_and_never_blocks_later_revisions()
    {
        // Arrange
        var invalid = BrandingEventFactory.Event(1, logo: BrandingEventFactory.Logo()) with { LogoSha256 = new string('c', 64) };

        // Act
        await sut.Apply(invalid, TestContext.Current.CancellationToken);
        await sut.Apply(BrandingEventFactory.Event(1), TestContext.Current.CancellationToken);

        // Assert
        store.Entries[0].Outcome.ShouldBe(BrandingInboxOutcome.Rejected);
        store.Entries[0].ReasonCode.ShouldBe("invalid-logo");
        store.State.ShouldNotBeNull();
    }

    [Fact]
    public async Task Apply_fences_the_projection_when_the_epoch_changes()
    {
        // Arrange
        await sut.Apply(BrandingEventFactory.Event(1), TestContext.Current.CancellationToken);
        var foreign = BrandingEventFactory.Event(1, epoch: Guid.CreateVersion7());

        // Act
        Func<Task> act = async () => await sut.Apply(foreign, TestContext.Current.CancellationToken);
        var thrown = await act.ShouldThrow<BrandingProjectionRecoveringException>();

        // Assert
        thrown.Message.ShouldContain("epoch-mismatch", StringComparison.Ordinal);
        store.Recovery.IsReady.ShouldBeFalse();
        store.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Apply_defers_every_event_while_recovering()
    {
        // Arrange
        await sut.Apply(BrandingEventFactory.Event(1), TestContext.Current.CancellationToken);
        store.SetRecovery(BrandingProjectionRecovery.Start("test", DateTimeOffset.UnixEpoch));
        await store.Save(TestContext.Current.CancellationToken);

        // Act
        Func<Task> act = async () => await sut.Apply(BrandingEventFactory.Event(2), TestContext.Current.CancellationToken);
        var thrown = await act.ShouldThrow<BrandingProjectionRecoveringException>();

        // Assert
        thrown.ShouldNotBeNull();
        store.State!.SourceRevision.ShouldBe(1);
    }

    [Fact]
    public async Task Apply_accepts_only_the_authorized_reseed_and_audits_a_same_epoch_reseed()
    {
        // Arrange
        await sut.Apply(BrandingEventFactory.Event(3), TestContext.Current.CancellationToken);
        var recovery = new BrandingProjectionRecoveryService(store, TimeProvider.System);
        await recovery.Begin("lost", TestContext.Current.CancellationToken);
        var reseed = BrandingEventFactory.Event(3, brandName: "Restored");
        var authorized = await recovery.AuthorizeReseed(
            new BrandingReseedRequest(BrandingEventFactory.Epoch, 3, reseed.EventId, reseed.SourceEpoch, 3, "lost", "INC-1", "operator"),
            TestContext.Current.CancellationToken);
        authorized.ShouldBeSuccess();

        // Act
        await sut.Apply(reseed, TestContext.Current.CancellationToken);

        // Assert
        store.State!.BrandName.ShouldBe("Restored");
        store.Recovery.IsReady.ShouldBeTrue();
        store.Audits.ShouldHaveSingleItem().Kind.ShouldBe(BrandingRecoveryAuditKind.SameEpochReseed);
    }

    [Fact]
    public async Task Apply_retires_the_old_epoch_after_an_epoch_transition()
    {
        // Arrange
        await sut.Apply(BrandingEventFactory.Event(3), TestContext.Current.CancellationToken);
        var recovery = new BrandingProjectionRecoveryService(store, TimeProvider.System);
        await recovery.Begin("restore", TestContext.Current.CancellationToken);
        var newEpoch = Guid.CreateVersion7();
        var reseed = BrandingEventFactory.Event(1, epoch: newEpoch);
        var authorization = await recovery.AuthorizeReseed(
            new BrandingReseedRequest(BrandingEventFactory.Epoch, 3, reseed.EventId, newEpoch, 1, "restore", "INC-2", "operator"),
            TestContext.Current.CancellationToken);
        authorization.ShouldBeSuccess();
        await sut.Apply(reseed, TestContext.Current.CancellationToken);

        // Act
        await sut.Apply(BrandingEventFactory.Event(4), TestContext.Current.CancellationToken);

        // Assert
        store.Audits.ShouldHaveSingleItem().Kind.ShouldBe(BrandingRecoveryAuditKind.EpochTransition);
        store.Entries[^1].Outcome.ShouldBe(BrandingInboxOutcome.Rejected);
        store.Entries[^1].ReasonCode.ShouldBe("superseded-epoch");
        store.State!.SourceEpoch.ShouldBe(newEpoch);
    }

    [Fact]
    public async Task Apply_rejects_an_authorized_reseed_whose_logo_is_invalid()
    {
        // Arrange
        await sut.Apply(BrandingEventFactory.Event(1), TestContext.Current.CancellationToken);
        var recovery = new BrandingProjectionRecoveryService(store, TimeProvider.System);
        await recovery.Begin("lost", TestContext.Current.CancellationToken);
        var reseed = BrandingEventFactory.Event(1, logo: BrandingEventFactory.Logo()) with { LogoSha256 = new string('d', 64) };
        var authorization = await recovery.AuthorizeReseed(
            new BrandingReseedRequest(BrandingEventFactory.Epoch, 1, reseed.EventId, reseed.SourceEpoch, 1, "lost", "INC-3", "operator"),
            TestContext.Current.CancellationToken);
        authorization.ShouldBeSuccess();

        // Act
        await sut.Apply(reseed, TestContext.Current.CancellationToken);

        // Assert
        store.Entries[^1].ReasonCode.ShouldBe("invalid-logo");
        store.Recovery.IsReady.ShouldBeFalse();
    }
}
