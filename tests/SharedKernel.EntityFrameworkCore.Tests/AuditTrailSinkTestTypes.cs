using Microsoft.EntityFrameworkCore;
using SharedKernel.AuditTrail;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Provides the audit entry, contexts and derived sink used by the save-changes audit sink tests.</summary>
internal static class AuditTrailSinkTestTypes
{
    /// <summary>A metadata-only audit entry stored in its own table.</summary>
    internal sealed class AuditEntry : IAuditTrailEntry
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.NewGuid();

        /// <inheritdoc />
        public DateTime OccurredAtUtc { get; init; } = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        /// <summary>Gets or sets the value a derived sink stamps after the entry joins the save.</summary>
        public string? Stamp { get; set; }
    }

    /// <summary>The context that stores audit entries.</summary>
    /// <param name="options">The context options.</param>
    internal sealed class AuditContext(DbContextOptions<AuditContext> options) : DbContext(options)
    {
        /// <summary>Gets the audit entries.</summary>
        public DbSet<AuditEntry> Entries => Set<AuditEntry>();

        /// <summary>Creates a context over a fresh in-memory database.</summary>
        /// <returns>The context.</returns>
        public static AuditContext Create() =>
            new(new DbContextOptionsBuilder<AuditContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
    }

    /// <summary>Another context, whose save must not receive audit entries meant for <see cref="AuditContext"/>.</summary>
    /// <param name="options">The context options.</param>
    internal sealed class OtherContext(DbContextOptions<OtherContext> options) : DbContext(options)
    {
        /// <summary>Creates a context over a fresh in-memory database.</summary>
        /// <returns>The context.</returns>
        public static OtherContext Create() =>
            new(new DbContextOptionsBuilder<OtherContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
    }

    /// <summary>A sink that stamps each entry after it joined the save, as an application with extra bookkeeping derives one.</summary>
    internal sealed class StampingSink : SaveChangesAuditTrailSink<AuditContext, AuditEntry>
    {
        /// <inheritdoc />
        protected override ValueTask OnAppended(AuditContext dbContext, AuditEntry entry, CancellationToken ct)
        {
            entry.Stamp = dbContext.Entry(entry).State.ToString();
            return ValueTask.CompletedTask;
        }
    }
}
