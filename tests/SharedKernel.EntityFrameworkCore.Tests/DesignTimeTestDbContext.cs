using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>An empty context that a design-time factory creates in tests.</summary>
/// <param name="options">The options that the factory built.</param>
internal sealed class DesignTimeTestDbContext(DbContextOptions<DesignTimeTestDbContext> options) : DbContext(options);
