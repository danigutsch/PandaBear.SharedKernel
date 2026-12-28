using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A design-time factory that reads the connection string from the first tool argument instead.</summary>
internal sealed class ArgumentDesignTimeTestDbContextFactory : DesignTimeDbContextFactory<DesignTimeTestDbContext>
{
    /// <inheritdoc />
    protected override string ConnectionStringName => "unused";

    /// <inheritdoc />
    protected override string ConnectionStringSource => "the first argument after '--'";

    /// <inheritdoc />
    protected override string? ReadConnectionString(string[] args) => args.FirstOrDefault();

    /// <inheritdoc />
    protected override void Configure(DbContextOptionsBuilder<DesignTimeTestDbContext> options, string connectionString) =>
        options.UseNpgsql(connectionString);

    /// <inheritdoc />
    protected override DesignTimeTestDbContext Create(DbContextOptions<DesignTimeTestDbContext> options) => new(options);
}
