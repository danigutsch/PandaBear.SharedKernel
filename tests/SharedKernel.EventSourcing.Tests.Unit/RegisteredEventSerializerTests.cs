using System.Text.Json;

namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Tests the registry-based event serializer.</summary>
public sealed class RegisteredEventSerializerTests
{
    private const string NameChangedType = EventSourcingTestFactory.NameChangedType;
    private const string TourPublishedType = EventSourcingTestFactory.TourPublishedType;

    [Fact]
    public void GetEventType_returns_the_registered_name_of_the_exact_type()
    {
        // Arrange
        var serializer = EventSourcingTestFactory.CreateSerializer();

        // Act
        var nameChanged = serializer.GetEventType(new NameChanged("Maria"));
        var tourPublished = serializer.GetEventType(new TourPublished("tour-1"));

        // Assert
        nameChanged.ShouldBe(NameChangedType);
        tourPublished.ShouldBe(TourPublishedType);
    }

    [Fact]
    public void Serializing_and_deserializing_round_trips_an_event()
    {
        // Arrange
        var serializer = EventSourcingTestFactory.CreateSerializer();
        var original = new NameChanged("Maria");

        // Act
        var json = serializer.Serialize(original);
        var restored = serializer.Deserialize(NameChangedType, json);

        // Assert
        json.ShouldBe("""{"Name":"Maria"}""");
        restored.ShouldBe(original);
    }

    [Fact]
    public void Serialize_rejects_an_unregistered_type_and_names_it()
    {
        // Arrange
        var serializer = RegisteredEventSerializer.CreateBuilder().Build();
        Func<object?> serialize = () => serializer.Serialize(new NameChanged("Maria"));

        // Act
        var exception = serialize.ShouldThrow<NotSupportedException>();

        // Assert
        exception.Message.ShouldContain(typeof(NameChanged).FullName!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_event_is_rejected_before_it_is_looked_up()
    {
        // Arrange
        var serializer = RegisteredEventSerializer.CreateBuilder().Build();
        Func<object?> serialize = () => serializer.Serialize(null!);
        Func<object?> getType = () => serializer.GetEventType(null!);

        // Act
        var serialized = serialize.ShouldThrow<ArgumentNullException>();
        var named = getType.ShouldThrow<ArgumentNullException>();

        // Assert
        serialized.ParamName.ShouldBe("eventData");
        named.ParamName.ShouldBe("eventData");
    }

    [Fact]
    public void GetEventType_rejects_an_unregistered_type()
    {
        // Arrange
        var serializer = RegisteredEventSerializer.CreateBuilder().Build();
        Func<object?> getType = () => serializer.GetEventType(new TourPublished("tour-1"));

        // Act, Assert
        getType.ShouldThrow<NotSupportedException>();
    }

    [Fact]
    public void Deserialize_rejects_an_unregistered_event_type()
    {
        // Arrange
        var serializer = EventSourcingTestFactory.CreateSerializer();
        Func<object?> deserialize = () => serializer.Deserialize("orders.unknown.v1", "{}");

        // Act
        var exception = deserialize.ShouldThrow<NotSupportedException>();

        // Assert
        exception.Message.ShouldContain("orders.unknown.v1", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Deserialize_requires_an_event_type_and_a_payload(string blank)
    {
        // Arrange
        var serializer = EventSourcingTestFactory.CreateSerializer();
        Func<object?> withoutType = () => serializer.Deserialize(blank, "{}");
        Func<object?> withoutPayload = () => serializer.Deserialize(NameChangedType, blank);

        // Act
        var typeException = withoutType.ShouldThrow<ArgumentException>();
        var payloadException = withoutPayload.ShouldThrow<ArgumentException>();

        // Assert
        typeException.ParamName.ShouldBe("eventType");
        payloadException.ParamName.ShouldBe("payloadJson");
    }

    [Fact]
    public void Deserialize_rejects_a_null_payload()
    {
        // Arrange
        var serializer = EventSourcingTestFactory.CreateSerializer();
        Func<object?> deserialize = () => serializer.Deserialize(NameChangedType, "null");

        // Act
        var exception = deserialize.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(NameChangedType, StringComparison.Ordinal);
    }

    [Fact]
    public void Deserialize_rejects_malformed_JSON()
    {
        // Arrange
        var serializer = EventSourcingTestFactory.CreateSerializer();
        Func<object?> deserialize = () => serializer.Deserialize(NameChangedType, "{");

        // Act, Assert
        deserialize.ShouldThrow<JsonException>();
    }

    [Fact]
    public void Deserialize_runs_the_read_validation_of_the_event()
    {
        // Arrange
        var serializer = RegisteredEventSerializer.CreateBuilder()
            .Add(
                TourPublishedType,
                TestEventJsonContext.Default.TourPublished,
                EventSourcingTestFactory.RejectBadTour)
            .Build();
        Func<object?> bad = () => serializer.Deserialize(TourPublishedType, """{"TourId":"bad"}""");

        // Act
        var good = serializer.Deserialize(TourPublishedType, """{"TourId":"tour-1"}""");
        var exception = bad.ShouldThrow<JsonException>();

        // Assert
        good.ShouldBe(new TourPublished("tour-1"));
        exception.Message.ShouldBe("The tour is not canonical.");
    }

    [Fact]
    public void Add_rejects_a_payload_type_that_is_already_registered()
    {
        // Arrange
        var builder = RegisteredEventSerializer.CreateBuilder().Add(NameChangedType, TestEventJsonContext.Default.NameChanged);
        Func<object?> addAgain = () => builder.Add("orders.name-changed.v2", TestEventJsonContext.Default.NameChanged);

        // Act
        var exception = addAgain.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("eventType");
        exception.Message.ShouldStartWith($"Event payload '{typeof(NameChanged).FullName}' is already registered.", StringComparison.Ordinal);
    }

    [Fact]
    public void Add_rejects_an_event_type_name_that_is_already_registered()
    {
        // Arrange
        var builder = RegisteredEventSerializer.CreateBuilder().Add(NameChangedType, TestEventJsonContext.Default.NameChanged);
        Func<object?> addAgain = () => builder.Add(NameChangedType, TestEventJsonContext.Default.TourPublished);

        // Act
        var exception = addAgain.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("eventType");
        exception.Message.ShouldStartWith($"Event type '{NameChangedType}' is already registered.", StringComparison.Ordinal);
    }

    [Fact]
    public void Add_rejects_a_blank_name_and_missing_metadata()
    {
        // Arrange
        var builder = RegisteredEventSerializer.CreateBuilder();
        Func<object?> blank = () => builder.Add(" ", TestEventJsonContext.Default.NameChanged);
        Func<object?> missing = () => builder.Add<NameChanged>(NameChangedType, null!);

        // Act
        var blankException = blank.ShouldThrow<ArgumentException>();
        var missingException = missing.ShouldThrow<ArgumentNullException>();

        // Assert
        blankException.ParamName.ShouldBe("eventType");
        missingException.ParamName.ShouldBe("typeInfo");
    }
}
