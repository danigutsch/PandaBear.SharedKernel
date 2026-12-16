using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Branding.Projection;
using SharedKernel.Testing;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Tests that the projection registrations resolve their services from the host's projection store.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.ProjectionCapability)]
public sealed class BrandingProjectionDependencyInjectionTests
{
    [Fact]
    public void The_applier_resolves_from_the_host_projection_store()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IBrandingProjectionStore>(new InMemoryBrandingProjectionStore());
        services.AddBrandingProjection();
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        // Act
        var applier = scope.ServiceProvider.GetRequiredService<BrandingProjectionApplier>();

        // Assert
        applier.ShouldNotBeNull();
        provider.GetRequiredService<TimeProvider>().ShouldBeSameAs(TimeProvider.System);
    }

    [Fact]
    public void The_recovery_service_resolves_from_the_host_projection_store()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IBrandingProjectionStore>(new InMemoryBrandingProjectionStore());
        services.AddBrandingProjectionRecovery();
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        // Act
        var recovery = scope.ServiceProvider.GetRequiredService<BrandingProjectionRecoveryService>();

        // Assert
        recovery.ShouldNotBeNull();
        provider.GetRequiredService<TimeProvider>().ShouldBeSameAs(TimeProvider.System);
    }

    [Fact]
    public void A_host_time_provider_is_kept()
    {
        // Arrange
        var hostTime = TimeProvider.System;
        var services = new ServiceCollection();
        services.AddSingleton(hostTime);

        // Act
        services.AddBrandingProjection().AddBrandingProjectionRecovery();
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetServices<TimeProvider>().ShouldHaveSingleItem().ShouldBeSameAs(hostTime);
    }

    [Fact]
    public void The_registrations_require_a_service_collection()
    {
        // Arrange
        Action addProjection = () => BrandingProjectionDependencyInjection.AddBrandingProjection(null!);
        Action addRecovery = () => BrandingProjectionDependencyInjection.AddBrandingProjectionRecovery(null!);

        // Act
        var projection = addProjection.ShouldThrow<ArgumentNullException>();
        var recovery = addRecovery.ShouldThrow<ArgumentNullException>();

        // Assert
        projection.ParamName.ShouldBe("services");
        recovery.ParamName.ShouldBe("services");
    }
}
