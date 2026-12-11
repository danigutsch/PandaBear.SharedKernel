using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Builds the PostgreSQL model of the default outbox and transport tables without opening a connection.</summary>
internal static class MessagingStorageShape
{
    /// <summary>Creates a context whose model holds the default outbox and transport tables.</summary>
    /// <returns>The context; the caller disposes it.</returns>
    public static MessagingStorageShapeDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<MessagingStorageShapeDbContext>()
            .UseNpgsql("Host=localhost;Database=messaging_storage_shape")
            .Options);

    /// <summary>Finds a table of the <c>messaging</c> schema in the design-time relational model.</summary>
    /// <param name="context">The context that owns the model.</param>
    /// <param name="tableName">The table name.</param>
    /// <returns>The table.</returns>
    public static ITable Table(DbContext context, string tableName) =>
        context.GetService<IDesignTimeModel>().Model.GetRelationalModel().FindTable(tableName, "messaging").ShouldNotBeNull();
}
