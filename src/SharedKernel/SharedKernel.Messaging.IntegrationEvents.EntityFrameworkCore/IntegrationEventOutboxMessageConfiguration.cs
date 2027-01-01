using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SharedKernel.EntityFrameworkCore;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Configures the durable integration event outbox message table.
/// </summary>
internal sealed class IntegrationEventOutboxMessageConfiguration : IEntityTypeConfiguration<IntegrationEventOutboxMessage>
{
    private readonly string schema;
    private readonly string tableName;
    private readonly bool excludeFromMigrations;

    /// <summary>Creates a configuration that maps to the default schema and outbox table.</summary>
    public IntegrationEventOutboxMessageConfiguration()
        : this(DatabaseSchemas.Messaging, IntegrationEventStorageOptions.DefaultOutboxTableName, excludeFromMigrations: false)
    {
    }

    /// <summary>
    /// Creates a configuration that maps to the given schema and table.
    /// </summary>
    /// <param name="schema">Schema that holds the table.</param>
    /// <param name="tableName">Name of the outbox table.</param>
    /// <param name="excludeFromMigrations">Whether EF migrations skip a table owned by another context.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="schema"/> or <paramref name="tableName"/> is <see langword="null"/>, empty, or white-space.</exception>
    public IntegrationEventOutboxMessageConfiguration(string schema, string tableName, bool excludeFromMigrations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        this.schema = schema;
        this.tableName = tableName;
        this.excludeFromMigrations = excludeFromMigrations;
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<IntegrationEventOutboxMessage> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (excludeFromMigrations)
        {
            builder.ToTable(tableName, schema, table => table.ExcludeFromMigrations());
        }
        else
        {
            builder.ToTable(tableName, schema);
        }

        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.HasIndex(message => new { message.PublishedAt, message.EnqueuedAt });
        builder.HasIndex(message => new { message.PublishedAt, message.NextPublishAttemptAt, message.EnqueuedAt });
        builder.Property(message => message.EnvelopeSpec).HasMaxLength(100).IsRequired();
        builder.Property(message => message.EnvelopeSpecVersion).HasMaxLength(20).IsRequired();
        builder.Property(message => message.EventId).HasMaxLength(200).IsRequired();
        builder.HasIndex(message => message.EventId).HasUniqueRule("integration-event.outbox-event");
        builder.HasIndex(message => new { message.WorkflowCorrelationId, message.EnqueuedAt, message.Id })
            .IsDescending(false, true, true);
        builder.Property(message => message.Source).HasConversion(static uri => uri.ToString(), static value => new Uri(value)).HasMaxLength(2048).IsRequired();
        builder.Property(message => message.EventType).HasMaxLength(EventEnvelope.EventTypeMaxLength).IsRequired();
        builder.Property(message => message.Subject).HasMaxLength(500);
        builder.Property(message => message.DataContentType).HasMaxLength(200);
        builder.Property(message => message.DataSchema).HasConversion(static uri => uri == null ? null : uri.ToString(), static value => value == null ? null : new Uri(value)).HasMaxLength(2048);
        builder.Property(message => message.Payload);
        builder.Property(message => message.PayloadEncoding).HasConversion<string>().HasMaxLength(20);
        builder.Property(message => message.ExtensionAttributesJson);
        builder.Property(message => message.LastPublishError).HasMaxLength(IntegrationEventOutboxMessage.LastPublishErrorMaxLength);
        builder.Property(message => message.ClaimedBy).HasMaxLength(IntegrationEventOutboxMessage.ClaimOwnerMaxLength);
        builder.Property(message => message.ClaimedUntil).IsConcurrencyToken();
    }
}
