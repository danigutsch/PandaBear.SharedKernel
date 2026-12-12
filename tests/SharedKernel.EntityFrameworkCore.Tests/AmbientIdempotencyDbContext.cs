using Microsoft.EntityFrameworkCore;
using Npgsql;
using SharedKernel.Idempotency.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A PostgreSQL context with the idempotency table and one business table, written in the same transaction.</summary>
/// <param name="options">The options.</param>
internal sealed class AmbientIdempotencyDbContext(DbContextOptions<AmbientIdempotencyDbContext> options) : DbContext(options)
{
    /// <summary>Creates a context over a PostgreSQL data source.</summary>
    /// <param name="dataSource">The data source.</param>
    /// <returns>The context.</returns>
    public static AmbientIdempotencyDbContext Create(NpgsqlDataSource dataSource) =>
        new(new DbContextOptionsBuilder<AmbientIdempotencyDbContext>().UseNpgsql(dataSource).Options);

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        new IdempotencyDbContextConfiguration<AmbientIdempotencyDbContext>().ConfigureModel(modelBuilder);
        modelBuilder.Entity<FirstMessagingBusinessRecord>(record =>
        {
            record.ToTable("business_records");
            record.HasKey(entity => entity.Id);
            record.Property(entity => entity.Id).ValueGeneratedNever();
        });
    }
}
