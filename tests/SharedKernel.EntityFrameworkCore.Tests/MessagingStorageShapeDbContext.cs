using Microsoft.EntityFrameworkCore;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Maps the default outbox and transport tables for PostgreSQL without opening a connection.</summary>
/// <param name="options">The PostgreSQL options of the context.</param>
internal sealed class MessagingStorageShapeDbContext(DbContextOptions<MessagingStorageShapeDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new IntegrationEventOutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new IntegrationEventTransportMessageConfiguration());
    }
}
