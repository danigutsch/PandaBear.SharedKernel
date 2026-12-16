using SharedKernel.Branding.Projection;
using SharedKernel.Testing;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Tests that the recovery service fences the projection and authorizes one reseed.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.ProjectionCapability)]
public sealed class BrandingProjectionRecoveryServiceTests
{
    private readonly InMemoryBrandingProjectionStore store = new();
    private readonly BrandingProjectionRecoveryService sut;

    /// <summary>Creates the BrandingProjectionRecoveryServiceTests fixture.</summary>
    public BrandingProjectionRecoveryServiceTests() => sut = new BrandingProjectionRecoveryService(store, TimeProvider.System);

    [Fact]
    public async Task Begin_fences_once()
    {
        // Arrange & Act
        var first = await sut.Begin("lost", TestContext.Current.CancellationToken);
        var second = await sut.Begin("again", TestContext.Current.CancellationToken);

        // Assert
        (first, second).ShouldBe((true, false));
        store.Recovery.Reason.ShouldBe("lost");
    }

    [Fact]
    public async Task AuthorizeReseed_requires_a_fenced_projection()
    {
        // Arrange
        var request = BrandingEventFactory.Request(null, null, BrandingEventFactory.Epoch, 1);

        // Act
        var result = await sut.AuthorizeReseed(request, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task AuthorizeReseed_requires_the_expected_watermark()
    {
        // Arrange
        await new BrandingProjectionApplier(store, TimeProvider.System).Apply(BrandingEventFactory.Event(2), TestContext.Current.CancellationToken);
        await sut.Begin("lost", TestContext.Current.CancellationToken);

        // Act
        var result = await sut.AuthorizeReseed(BrandingEventFactory.Request(BrandingEventFactory.Epoch, 1, BrandingEventFactory.Epoch, 2), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task AuthorizeReseed_refuses_a_same_epoch_reseed_that_moves_backwards()
    {
        // Arrange
        await new BrandingProjectionApplier(store, TimeProvider.System).Apply(BrandingEventFactory.Event(5), TestContext.Current.CancellationToken);
        await sut.Begin("lost", TestContext.Current.CancellationToken);

        // Act
        var result = await sut.AuthorizeReseed(BrandingEventFactory.Request(BrandingEventFactory.Epoch, 5, BrandingEventFactory.Epoch, 4), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task AuthorizeReseed_refuses_an_empty_identity()
    {
        // Arrange
        await sut.Begin("lost", TestContext.Current.CancellationToken);
        var request = BrandingEventFactory.Request(null, null, Guid.Empty, 1);

        // Act
        var result = await sut.AuthorizeReseed(request, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task AuthorizeReseed_records_the_authorization_when_the_projection_was_lost()
    {
        // Arrange
        await sut.Begin("lost", TestContext.Current.CancellationToken);
        var request = BrandingEventFactory.Request(null, null, BrandingEventFactory.Epoch, 7);

        // Act
        var result = await sut.AuthorizeReseed(request, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess();
        store.Recovery.Authorization.ShouldNotBeNull().Matches(request.EventId, request.TargetEpoch, 7).ShouldBeTrue();
    }
}
