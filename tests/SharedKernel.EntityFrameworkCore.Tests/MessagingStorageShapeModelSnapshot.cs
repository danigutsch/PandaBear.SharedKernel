using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Records the outbox and transport tables as consumers' migrations already created them, in the form
/// <c>dotnet ef migrations add</c> writes a model snapshot. A database migrated from this shape must need no new
/// migration.
/// </summary>
[DbContext(typeof(MessagingStorageShapeDbContext))]
internal sealed class MessagingStorageShapeModelSnapshot : ModelSnapshot
{
    private const string Timestamp = "timestamp with time zone";
    private const string Text = "text";

    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("Relational:MaxIdentifierLength", 63);
        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore.IntegrationEventOutboxMessage", b =>
        {
            b.Property<Guid>("Id").HasColumnType("uuid");
            b.Property<string>("ClaimedBy").HasMaxLength(100).HasColumnType("character varying(100)");
            b.Property<DateTimeOffset?>("ClaimedUntil").IsConcurrencyToken().HasColumnType(Timestamp);
            b.Property<string>("DataContentType").HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("DataSchema").HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<DateTimeOffset>("EnqueuedAt").HasColumnType(Timestamp);
            b.Property<string>("EnvelopeSpec").IsRequired().HasMaxLength(100).HasColumnType("character varying(100)");
            b.Property<string>("EnvelopeSpecVersion").IsRequired().HasMaxLength(20).HasColumnType("character varying(20)");
            b.Property<string>("EventId").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("EventType").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<int?>("EventVersion").HasColumnType("integer");
            b.Property<string>("ExtensionAttributesJson").HasColumnType(Text);
            b.Property<DateTimeOffset?>("LastPublishAttemptAt").HasColumnType(Timestamp);
            b.Property<string>("LastPublishError").HasMaxLength(2000).HasColumnType("character varying(2000)");
            b.Property<DateTimeOffset?>("NextPublishAttemptAt").HasColumnType(Timestamp);
            b.Property<string>("Payload").HasColumnType(Text);
            b.Property<string>("PayloadEncoding").IsRequired().HasMaxLength(20).HasColumnType("character varying(20)");
            b.Property<int>("PublishAttempts").HasColumnType("integer");
            b.Property<DateTimeOffset?>("PublishedAt").HasColumnType(Timestamp);
            b.Property<string>("Source").IsRequired().HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<string>("Subject").HasMaxLength(500).HasColumnType("character varying(500)");
            b.Property<DateTimeOffset?>("Time").HasColumnType(Timestamp);
            b.Property<Guid?>("WorkflowCorrelationId").HasColumnType("uuid");
            b.HasKey("Id");
            b.HasIndex("EventId").IsUnique();
            b.HasIndex("PublishedAt", "EnqueuedAt");
            b.HasIndex("PublishedAt", "NextPublishAttemptAt", "EnqueuedAt");
            b.HasIndex("WorkflowCorrelationId", "EnqueuedAt", "Id").IsDescending(false, true, true);
            b.ToTable("outbox_messages", "messaging");
        });

        modelBuilder.Entity("SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore.IntegrationEventTransportMessage", b =>
        {
            b.Property<Guid>("Id").HasColumnType("uuid");
            b.Property<string>("ClaimedBy").HasMaxLength(100).HasColumnType("character varying(100)");
            b.Property<DateTimeOffset?>("ClaimedUntil").IsConcurrencyToken().HasColumnType(Timestamp);
            b.Property<int>("ConsumeAttempts").HasColumnType("integer");
            b.Property<string>("ConsumerName").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("DataContentType").HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("DataSchema").HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<string>("EnvelopeSpec").IsRequired().HasMaxLength(100).HasColumnType("character varying(100)");
            b.Property<string>("EnvelopeSpecVersion").IsRequired().HasMaxLength(20).HasColumnType("character varying(20)");
            b.Property<string>("EventId").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("EventType").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<int?>("EventVersion").HasColumnType("integer");
            b.Property<string>("ExtensionAttributesJson").HasColumnType(Text);
            b.Property<DateTimeOffset?>("LastConsumeAttemptAt").HasColumnType(Timestamp);
            b.Property<string>("LastConsumeError").HasMaxLength(2000).HasColumnType("character varying(2000)");
            b.Property<DateTimeOffset?>("NextConsumeAttemptAt").HasColumnType(Timestamp);
            b.Property<string>("Payload").HasColumnType(Text);
            b.Property<string>("PayloadEncoding").IsRequired().HasMaxLength(20).HasColumnType("character varying(20)");
            b.Property<DateTimeOffset?>("PoisonedAt").HasColumnType(Timestamp);
            b.Property<DateTimeOffset?>("ProcessedAt").HasColumnType(Timestamp);
            b.Property<DateTimeOffset>("ReceivedAt").HasColumnType(Timestamp);
            b.Property<string>("Source").IsRequired().HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<string>("Subject").HasMaxLength(500).HasColumnType("character varying(500)");
            b.Property<DateTimeOffset?>("Time").HasColumnType(Timestamp);
            b.Property<Guid?>("WorkflowCorrelationId").HasColumnType("uuid");
            b.HasKey("Id");
            b.HasIndex("ConsumerName", "EventId").IsUnique();
            b.HasIndex("ConsumerName", "PoisonedAt");
            b.HasIndex("ConsumerName", "ProcessedAt", "NextConsumeAttemptAt", "ReceivedAt");
            b.HasIndex("ConsumerName", "WorkflowCorrelationId", "ReceivedAt", "Id").IsDescending(false, false, true, true);
            b.ToTable("transport_messages", "messaging");
        });
    }
}
