using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Tests that the outbox and transport tables keep the PostgreSQL shape that consumers' migrations already created.
/// </summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraitValues.IntegrationEventTransport)]
public sealed class MessagingStorageShapeTests
{
    private static readonly string[] EnvelopeColumns =
    [
        "DataContentType", "DataSchema", "EnvelopeSpec", "EnvelopeSpecVersion", "EventId", "EventType", "EventVersion",
        "ExtensionAttributesJson", "Payload", "PayloadEncoding", "Source", "Subject", "Time",
    ];

    [Fact]
    public void A_database_migrated_from_the_recorded_shape_needs_no_new_migration()
    {
        // Arrange
        using var context = MessagingStorageShape.CreateContext();

        // Act
        var pending = context.Database.HasPendingModelChanges();

        // Assert
        pending.ShouldBeFalse();
    }

    [Theory]
    [InlineData("outbox_messages")]
    [InlineData("transport_messages")]
    public void Envelope_fields_keep_their_unprefixed_column_names(string tableName)
    {
        // Arrange
        using var context = MessagingStorageShape.CreateContext();

        // Act
        var columns = MessagingStorageShape.Table(context, tableName).Columns.Select(column => column.Name).ToArray();

        // Assert
        EnvelopeColumns.Except(columns).ShouldBeEmpty();
    }

    [Fact]
    public void Event_identity_indexes_keep_their_names_and_columns()
    {
        // Arrange
        using var context = MessagingStorageShape.CreateContext();

        // Act
        var outboxIndex = MessagingStorageShape.Table(context, "outbox_messages").Indexes
            .Where(index => index.IsUnique)
            .ShouldHaveSingleItem();
        var transportIndex = MessagingStorageShape.Table(context, "transport_messages").Indexes
            .Where(index => index.IsUnique)
            .ShouldHaveSingleItem();

        // Assert
        outboxIndex.Name.ShouldBe("IX_outbox_messages_EventId");
        outboxIndex.Columns.Select(column => column.Name).ShouldBe(["EventId"]);
        transportIndex.Name.ShouldBe("IX_transport_messages_ConsumerName_EventId");
        transportIndex.Columns.Select(column => column.Name).ShouldBe(["ConsumerName", "EventId"]);
    }
}
