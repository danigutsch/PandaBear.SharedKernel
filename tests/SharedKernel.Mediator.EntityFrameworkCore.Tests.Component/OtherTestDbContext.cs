using Microsoft.EntityFrameworkCore;

namespace SharedKernel.Mediator.EntityFrameworkCore.Tests.Component;

/// <summary>A second empty test context, used to show that registrations are per context type.</summary>
/// <param name="options">The options that configure the context.</param>
internal sealed class OtherTestDbContext(DbContextOptions<OtherTestDbContext> options) : DbContext(options);
