using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Messaging.IntegrationEvents.Tests.Component;

/// <summary>Tests that an oversized integration event payload is refused where it is serialized.</summary>
public sealed class LimitedIntegrationEventSerializerTests
{
    private static readonly TestIntegrationEvent Created = new(Guid.NewGuid(), DateTimeOffset.UnixEpoch, "Serra");

    [Fact]
    public void A_payload_within_the_limit_passes_through_unchanged()
    {
        // Arrange
        var inner = new FixedPayloadIntegrationEventSerializer("12345");
        var serializer = new LimitedIntegrationEventSerializer(inner, new IntegrationEventPayloadLimits(5));

        // Act
        var payload = serializer.Serialize(Created);
        var serialized = serializer.SerializePayload(Created);

        // Assert
        payload.ShouldBe("12345");
        serialized.ShouldBe(new SerializedIntegrationEventPayload("12345", EventPayloadEncoding.Json, "application/json"));
    }

    [Fact]
    public void A_payload_over_the_limit_is_refused_without_repeating_it()
    {
        // Arrange
        var serializer = new LimitedIntegrationEventSerializer(new FixedPayloadIntegrationEventSerializer("secret-12"), new IntegrationEventPayloadLimits(8));
        Func<object?> serialize = () => serializer.Serialize(Created);
        Func<object?> serializePayload = () => serializer.SerializePayload(Created);

        // Act
        var failure = serialize.ShouldThrow<InvalidOperationException>();
        var payloadFailure = serializePayload.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldBe("The 'admin.tour.created' integration event payload exceeds the configured byte limit.");
        payloadFailure.Message.ShouldBe(failure.Message);
    }

    [Fact]
    public void The_limit_counts_utf8_bytes_and_a_contract_can_have_its_own_limit()
    {
        // Arrange
        var inner = new FixedPayloadIntegrationEventSerializer("ãããã");
        var tight = new LimitedIntegrationEventSerializer(inner, new IntegrationEventPayloadLimits(100).For<TestIntegrationEvent>(7));
        var roomy = new LimitedIntegrationEventSerializer(inner, new IntegrationEventPayloadLimits(7).For<TestIntegrationEvent>(8));
        Func<object?> overLimit = () => tight.Serialize(Created);

        // Act
        var accepted = roomy.Serialize(Created);
        var failure = overLimit.ShouldThrow<InvalidOperationException>();

        // Assert
        accepted.ShouldBe("ãããã");
        failure.Message.ShouldContain("admin.tour.created", StringComparison.Ordinal);
    }

    [Fact]
    public void LimitIntegrationEventPayloads_wraps_the_registered_serializer_and_keeps_its_lifetime()
    {
        // Arrange
        var inner = new FixedPayloadIntegrationEventSerializer("123456");
        var services = new ServiceCollection();
        services.AddSingleton<IIntegrationEventSerializer>(inner);
        services.LimitIntegrationEventPayloads(new IntegrationEventPayloadLimits(5));
        using var provider = services.BuildServiceProvider();
        var resolved = provider.GetRequiredService<IIntegrationEventSerializer>();
        Func<object?> serialize = () => resolved.Serialize(Created);

        // Act
        serialize.ShouldThrow<InvalidOperationException>();

        // Assert
        resolved.ShouldBeOfType<LimitedIntegrationEventSerializer>();
        resolved.ShouldBeSameAs(provider.GetRequiredService<IIntegrationEventSerializer>());
        inner.Calls.ShouldBe(1);
    }

    [Fact]
    public void LimitIntegrationEventPayloads_wraps_a_type_and_a_factory_registration()
    {
        // Arrange
        var byType = new ServiceCollection();
        byType.AddSingleton<IIntegrationEventSerializer, TypeRegisteredSerializer>();
        byType.LimitIntegrationEventPayloads(new IntegrationEventPayloadLimits(100));
        var byFactory = new ServiceCollection();
        byFactory.AddScoped<IIntegrationEventSerializer>(_ => new FixedPayloadIntegrationEventSerializer("ok"));
        byFactory.LimitIntegrationEventPayloads(new IntegrationEventPayloadLimits(100));
        using var typeProvider = byType.BuildServiceProvider();
        using var factoryProvider = byFactory.BuildServiceProvider();

        // Act
        var typed = typeProvider.GetRequiredService<IIntegrationEventSerializer>().Serialize(Created);
        using var scope = factoryProvider.CreateScope();
        var made = scope.ServiceProvider.GetRequiredService<IIntegrationEventSerializer>().Serialize(Created);

        // Assert
        typed.ShouldBe("typed");
        made.ShouldBe("ok");
    }

    [Fact]
    public void LimitIntegrationEventPayloads_requires_a_registered_serializer_and_valid_arguments()
    {
        // Arrange
        var limits = new IntegrationEventPayloadLimits(5);
        var empty = new ServiceCollection();
        Func<object?> withoutSerializer = () => empty.LimitIntegrationEventPayloads(limits);
        Func<object?> withoutServices = () => IntegrationEventPayloadLimitServiceCollectionExtensions.LimitIntegrationEventPayloads(null!, limits);
        Func<object?> withoutLimits = () => empty.LimitIntegrationEventPayloads(null!);
        Func<object?> noDefault = () => new IntegrationEventPayloadLimits(0);
        Func<object?> noEventLimit = () => limits.For<TestIntegrationEvent>(0);
        Func<object?> withoutInner = () => new LimitedIntegrationEventSerializer(null!, limits);
        Func<object?> withoutLimitsForSerializer = () => new LimitedIntegrationEventSerializer(new FixedPayloadIntegrationEventSerializer("x"), null!);

        // Act, Assert
        withoutSerializer.ShouldThrow<InvalidOperationException>().Message
            .ShouldBe("Register the integration event serializer before limiting its payloads.");
        withoutServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
        withoutLimits.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("limits");
        noDefault.ShouldThrow<ArgumentOutOfRangeException>();
        noEventLimit.ShouldThrow<ArgumentOutOfRangeException>();
        withoutInner.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("inner");
        withoutLimitsForSerializer.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("limits");
    }
}
