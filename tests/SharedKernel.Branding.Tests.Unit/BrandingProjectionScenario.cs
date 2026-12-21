using SharedKernel.Branding.IntegrationEvents;
using SharedKernel.Branding.Projection;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>An in-memory Branding projection with its applier and recovery service, and named steps that bring it to a starting state.</summary>
internal sealed class BrandingProjectionScenario
{
    /// <summary>Initializes an empty, ready projection.</summary>
    public BrandingProjectionScenario()
    {
        Applier = new BrandingProjectionApplier(Store, TimeProvider.System);
        Recovery = new BrandingProjectionRecoveryService(Store, TimeProvider.System);
    }

    /// <summary>Gets the store the tests observe.</summary>
    public InMemoryBrandingProjectionStore Store { get; } = new();

    /// <summary>Gets the applier under test.</summary>
    public BrandingProjectionApplier Applier { get; }

    /// <summary>Gets the recovery service under test.</summary>
    public BrandingProjectionRecoveryService Recovery { get; }

    /// <summary>Applies <paramref name="incoming"/> as the starting state.</summary>
    public async Task Seed(BrandingSettingsChangedIntegrationEvent incoming, CancellationToken cancellationToken) =>
        await Applier.Apply(incoming, cancellationToken);

    /// <summary>Fences the projection for <paramref name="reason"/> as the starting state.</summary>
    public async Task Fence(string reason, CancellationToken cancellationToken) =>
        await Recovery.Begin(reason, cancellationToken);

    /// <summary>Authorizes <paramref name="request"/> on a fenced projection as the starting state; setup fails when it is refused.</summary>
    public async Task AuthorizeReseed(BrandingReseedRequest request, CancellationToken cancellationToken)
    {
        var authorization = await Recovery.AuthorizeReseed(request, cancellationToken);
        authorization.ShouldBeSuccess();
    }
}
