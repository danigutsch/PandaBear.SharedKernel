using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Sqlite.Tests.Integration;

/// <summary>A SQLite context whose keys carry rules: an integer key, a key next to a unique index, a split table and an owned table.</summary>
/// <param name="options">The options.</param>
internal sealed class ParcelDbContext(DbContextOptions<ParcelDbContext> options) : DbContext(options)
{
    /// <summary>The rule of the parcel key.</summary>
    internal const string ParcelRule = "parcel.id";

    /// <summary>The rule of the unique parcel label.</summary>
    internal const string LabelRule = "parcel.label";

    /// <summary>The rule of the composite key of the owned stops.</summary>
    internal const string StopRule = "parcel.stop";

    /// <summary>The rule of the integer depot key.</summary>
    internal const string DepotRule = "depot.id";

    /// <summary>Creates a context on an open connection.</summary>
    /// <param name="connection">The connection.</param>
    /// <returns>The context.</returns>
    internal static ParcelDbContext Create(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<ParcelDbContext>().UseSqlite(connection).Options);

    /// <summary>Saves one row in its own context.</summary>
    /// <param name="connection">The connection.</param>
    /// <param name="row">The row.</param>
    /// <param name="ct">The cancellation token.</param>
    internal static async Task Seed(SqliteConnection connection, object row, CancellationToken ct)
    {
        await using var context = Create(connection);
        context.Add(row);
        await context.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Parcel>(parcel =>
        {
            parcel.ToTable("parcels");
            parcel.HasKey(entity => entity.Id);
            parcel.Property(entity => entity.Id).ValueGeneratedNever();
            parcel.HasIndex(entity => entity.Label).HasUniqueRule(LabelRule);
            parcel.HasOne(entity => entity.Weight).WithOne().HasForeignKey<ParcelWeight>(weight => weight.Id);
            parcel.OwnsMany(entity => entity.Stops, stop =>
            {
                stop.ToTable("parcel_stops");
                stop.WithOwner().HasForeignKey("ParcelId");
                stop.Property(entity => entity.Number).ValueGeneratedNever();
                stop.HasKey("ParcelId", nameof(ParcelStop.Number)).HasUniqueRule(StopRule);
            });
        });
        modelBuilder.Entity<ParcelWeight>(weight =>
        {
            weight.ToTable("parcels");
            weight.HasKey(entity => entity.Id).HasUniqueRule(ParcelRule);
        });
        modelBuilder.Entity<Depot>(depot =>
        {
            depot.HasKey(entity => entity.Id).HasUniqueRule(DepotRule);
            depot.Property(entity => entity.Id).ValueGeneratedNever();
        });
    }

    /// <summary>A parcel that shares its table with its weight.</summary>
    internal sealed class Parcel
    {
        /// <summary>Gets the caller-sent ID.</summary>
        public Guid Id { get; init; }

        /// <summary>Gets the unique label.</summary>
        public string Label { get; init; } = Guid.NewGuid().ToString("N");

        /// <summary>Gets the weight in the same row.</summary>
        public ParcelWeight? Weight { get; init; }

        /// <summary>Gets the owned stops.</summary>
        public List<ParcelStop> Stops { get; } = [];
    }

    /// <summary>The weight of a parcel.</summary>
    internal sealed class ParcelWeight
    {
        /// <summary>Gets the ID of the parcel.</summary>
        public Guid Id { get; init; }

        /// <summary>Gets the weight in grams.</summary>
        public int Grams { get; init; } = 1;
    }

    /// <summary>A stop that its parcel owns.</summary>
    internal sealed class ParcelStop
    {
        /// <summary>Gets the number of the stop within its parcel.</summary>
        public int Number { get; init; }
    }

    /// <summary>A row with an integer key, which SQLite stores as the row ID.</summary>
    internal sealed class Depot
    {
        /// <summary>Gets the ID.</summary>
        public int Id { get; init; }
    }
}
