using Microsoft.Extensions.Hosting;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Tests when the hosted outbox relay publishes in the background and when it stays idle.
/// </summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraitValues.IntegrationEventTransport)]
public sealed class HostedOutboxRelayTests
{
    [Fact]
    public async Task Hosted_relay_publishes_pending_messages_by_default()
    {
        // Arrange
        await using var scenario = await HostedOutboxRelayScenario.Create();

        // Act
        _ = await scenario.Start();
        var published = await scenario.WaitForPublication(TimeSpan.FromSeconds(10));

        // Assert
        published.ShouldBeTrue();
        scenario.MessageIsPending.ShouldBeFalse();
    }

    [Fact]
    public async Task Hosted_relay_stays_idle_when_background_publication_is_off()
    {
        // Arrange
        await using var scenario = await HostedOutboxRelayScenario.Create(options => options.PublishInBackground = false);

        // Act
        var loop = await scenario.Start();
        await loop.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        loop.IsCompletedSuccessfully.ShouldBeTrue();
        scenario.Publisher.Attempts.ShouldBe(0);
        scenario.MessageIsPending.ShouldBeTrue();
    }

    [Theory]
    [InlineData("OpenApiGeneration", "GetDocument.Insider", false)]
    [InlineData("OpenApiGeneration", "Example.Api", true)]
    [InlineData("Production", "GetDocument.Insider", true)]
    public void Background_delivery_never_runs_in_the_OpenApi_document_generator(
        string environmentName, string entryAssemblyName, bool expected)
    {
        // Arrange
        var environment = new HostApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = environmentName,
        }).Environment;

        // Act
        var allowed = IntegrationEventBackgroundDelivery.IsAllowed(environment, entryAssemblyName);

        // Assert
        allowed.ShouldBe(expected);
    }

    [Fact]
    public void Background_delivery_runs_in_a_container_without_a_host()
    {
        // Act
        var allowed = IntegrationEventBackgroundDelivery.IsAllowed(environment: null, "GetDocument.Insider");

        // Assert
        allowed.ShouldBeTrue();
    }
}
