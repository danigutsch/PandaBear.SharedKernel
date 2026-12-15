using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Context that applies the Branding source and projection model configurations and the outbox.</summary>
/// <param name="options">The EF Core options.</param>
/// <param name="configurations">The model configurations applied in OnModelCreating.</param>
internal sealed class BrandingTestDbContext(
    DbContextOptions<BrandingTestDbContext> options,
    IEnumerable<IDbContextConfiguration<BrandingTestDbContext>> configurations) : DbContext(options)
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
