using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Sqlite.Tests.Integration;

/// <summary>Tests that a repeated key in a real SQLite database is reported by the rule of that key.</summary>
[Trait("Scope", "Integration")]
[Trait("Capability", "UniqueViolations")]
public sealed class KeyRuleTests : IAsyncLifetime
{
    private static readonly SqliteConstraintViolationParser Parser = new();

    private readonly SqliteConnection connection = new("Data Source=:memory:");

    /// <summary>Opens the database and creates the schema.</summary>
    public async ValueTask InitializeAsync()
    {
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var context = ParcelDbContext.Create(connection);
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await connection.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_repeated_key_of_a_split_table_is_reported_by_the_rule_of_the_key(bool translateConflicts)
    {
        // Arrange
        var id = Guid.CreateVersion7();
        await ParcelDbContext.Seed(connection, new ParcelDbContext.Parcel { Id = id, Weight = new ParcelDbContext.ParcelWeight { Id = id } }, TestContext.Current.CancellationToken);
        await using var repeat = ParcelDbContext.Create(connection);
        repeat.Add(new ParcelDbContext.Parcel { Id = id, Weight = new ParcelDbContext.ParcelWeight { Id = id } });

        // Act
        var thrown = await SaveOutcomes.ExpectRule(repeat, Parser, translateConflicts);

        // Assert
        thrown.Rule.ShouldBe(ParcelDbContext.ParcelRule);
        thrown.InnerException.ShouldBeOfType<DbUpdateException>();
    }

    [Fact]
    public async Task A_repeated_integer_key_is_reported_by_the_rule_of_the_key()
    {
        // Arrange
        await ParcelDbContext.Seed(connection, new ParcelDbContext.Depot { Id = 7 }, TestContext.Current.CancellationToken);
        await using var repeat = ParcelDbContext.Create(connection);
        repeat.Add(new ParcelDbContext.Depot { Id = 7 });

        // Act
        var thrown = await SaveOutcomes.ExpectRule(repeat, Parser);

        // Assert
        thrown.Rule.ShouldBe(ParcelDbContext.DepotRule);
    }

    [Fact]
    public async Task A_repeated_composite_key_of_an_owned_type_is_reported_by_its_own_rule()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await ParcelDbContext.Seed(connection, new ParcelDbContext.Parcel { Id = Guid.CreateVersion7() }, TestContext.Current.CancellationToken);
        await using var first = ParcelDbContext.Create(connection);
        await using var second = ParcelDbContext.Create(connection);
        var firstParcels = await first.Set<ParcelDbContext.Parcel>().ToListAsync(ct);
        var secondParcels = await second.Set<ParcelDbContext.Parcel>().ToListAsync(ct);
        firstParcels.ShouldHaveSingleItem().Stops.Add(new ParcelDbContext.ParcelStop { Number = 1 });
        secondParcels.ShouldHaveSingleItem().Stops.Add(new ParcelDbContext.ParcelStop { Number = 1 });
        await first.SaveChangesAsync(ct);

        // Act
        var thrown = await SaveOutcomes.ExpectRule(second, Parser);

        // Assert
        thrown.Rule.ShouldBe(ParcelDbContext.StopRule);
    }

    [Fact]
    public async Task A_repeat_that_violates_the_key_and_a_unique_index_is_reported_by_the_rule_of_the_index()
    {
        // Arrange
        var id = Guid.CreateVersion7();
        await ParcelDbContext.Seed(connection, new ParcelDbContext.Parcel { Id = id, Label = "same", Weight = new ParcelDbContext.ParcelWeight { Id = id } }, TestContext.Current.CancellationToken);
        await using var repeat = ParcelDbContext.Create(connection);
        repeat.Add(new ParcelDbContext.Parcel { Id = id, Label = "same", Weight = new ParcelDbContext.ParcelWeight { Id = id } });

        // Act
        var thrown = await SaveOutcomes.ExpectRule(repeat, Parser);

        // Assert
        thrown.Rule.ShouldBe(ParcelDbContext.LabelRule);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_blank_rule_is_rejected(string rule)
    {
        // Arrange
        var builder = new ModelBuilder().Entity<Account>().HasKey(account => account.Id);
        Action act = () => builder.HasUniqueRule(rule);

        // Act & Assert
        act.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_null_builder_is_rejected()
    {
        // Arrange
        Action act = () => UniqueRuleBuilderExtensions.HasUniqueRule(null!, "rule");

        // Act & Assert
        act.ShouldThrow<ArgumentNullException>();
    }
}
