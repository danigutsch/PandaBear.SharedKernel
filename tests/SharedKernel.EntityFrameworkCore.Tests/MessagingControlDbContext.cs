using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// In-memory test context that applies every supplied model configuration, used only by the operator-control tests to host
/// the outbox and transport models together.
/// </summary>
/// <remarks>
/// EF Core caches a built model per context type. Other tests register <see cref="ConsumerTransportDbContext"/> without
/// the outbox, so sharing that type would let whichever test builds the model first decide whether the outbox is mapped.
/// </remarks>
/// <param name="options">The EF Core options used to configure the context.</param>
/// <param name="configurations">Model configurations applied in OnModelCreating.</param>
internal sealed class MessagingControlDbContext(
    DbContextOptions<MessagingControlDbContext> options,
    IEnumerable<IDbContextConfiguration<MessagingControlDbContext>> configurations) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        foreach (var configuration in configurations)
        {
            configuration.ConfigureModel(modelBuilder);
        }
    }
}
