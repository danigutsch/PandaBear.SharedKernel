using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A design-time factory as an application writes it: a name, a provider and a constructor call.</summary>
/// <param name="connectionStringName">The connection string name.</param>
internal sealed class DesignTimeTestDbContextFactory(string connectionStringName) : DesignTimeDbContextFactory<DesignTimeTestDbContext>
{
    /// <inheritdoc />
    protected override string ConnectionStringName => connectionStringName;

    /// <inheritdoc />
    protected override void Configure(DbContextOptionsBuilder<DesignTimeTestDbContext> options, string connectionString) =>
        options.UseNpgsql(connectionString);

    /// <inheritdoc />
    protected override DesignTimeTestDbContext Create(DbContextOptions<DesignTimeTestDbContext> options) => new(options);
}
