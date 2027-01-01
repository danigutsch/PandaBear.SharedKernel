using Microsoft.EntityFrameworkCore;
using Npgsql;
using SharedKernel.BuildingBlocks;
using SharedKernel.EntityFrameworkCore.Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests on a real PostgreSQL server that a repeated key is reported by the rule of that key.</summary>
/// <param name="fixture">Shared PostgreSQL fixture that supplies the isolated database.</param>
[Trait(TestTraitNames.ScopeName, "integration")]
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
public sealed class PostgreSqlKeyRuleTests(PostgreSqlFixture fixture) : IAsyncLifetime
{
    private static readonly NpgsqlConstraintViolationParser Parser = new();

    private PostgreSqlTestDatabaseLease? database;
    private NpgsqlDataSource? dataSource;

    private NpgsqlDataSource DataSource => dataSource ?? throw new InvalidOperationException("The database is not initialized.");

    /// <summary>Leases an isolated database and creates the schema.</summary>
    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        database = await fixture.CreateIsolatedDatabase(ct);
        dataSource = database.CreateDataSource(nameof(PostgreSqlKeyRuleTests));
        await using var context = KeyRuleDbContext.Create(DataSource);
        await context.Database.EnsureCreatedAsync(ct);
    }

    /// <summary>Releases the data source and the database.</summary>
    public async ValueTask DisposeAsync()
    {
        if (dataSource is not null)
        {
            await dataSource.DisposeAsync();
        }

        if (database is not null)
        {
            await database.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(KeyRuleCase.OwnTable, KeyRuleDbContext.OrderRule)]
    [InlineData(KeyRuleCase.SameTableNameInAnotherSchema, KeyRuleDbContext.ArchivedOrderRule)]
    [InlineData(KeyRuleCase.SplitTable, KeyRuleDbContext.ContractRule)]
    [InlineData(KeyRuleCase.DerivedTypeInBaseTable, KeyRuleDbContext.PaymentRule)]
    [InlineData(KeyRuleCase.TablePerType, KeyRuleDbContext.PartyRule)]
    [InlineData(KeyRuleCase.TablePerConcreteType, KeyRuleDbContext.AssetRule)]
    [InlineData(KeyRuleCase.AlternateKey, KeyRuleDbContext.TicketNumberRule)]
    public async Task A_repeated_key_is_reported_by_the_rule_of_the_key(KeyRuleCase mapping, string expectedRule)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.CreateVersion7();
        await using (var first = KeyRuleDbContext.Create(DataSource))
        {
            first.Add(KeyRuleDbContext.CreateRow(mapping, id));
            await first.SaveChangesAsync(ct);
        }

        await using var repeat = KeyRuleDbContext.Create(DataSource);
        repeat.Add(KeyRuleDbContext.CreateRow(mapping, id));
        await using var repeatWithConflicts = KeyRuleDbContext.Create(DataSource);
        repeatWithConflicts.Add(KeyRuleDbContext.CreateRow(mapping, id));

        // Act
        var save = async () => await repeat.SaveChangesTranslatingUniqueViolations(Parser, ct);
        var thrown = await save.ShouldThrow<UniqueConstraintViolationException>();
        var saveWithConflicts = async () => await repeatWithConflicts.SaveChangesTranslatingConflicts(Parser, ct);
        var thrownWithConflicts = await saveWithConflicts.ShouldThrow<UniqueConstraintViolationException>();

        // Assert
        thrown.Rule.ShouldBe(expectedRule);
        thrownWithConflicts.Rule.ShouldBe(expectedRule);
        thrown.InnerException.ShouldBeOfType<DbUpdateException>().InnerException.ShouldBeOfType<PostgresException>()
            .SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task A_repeated_key_without_a_rule_propagates_unchanged_although_another_schema_has_a_rule_for_the_same_name()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.CreateVersion7();
        await using (var first = KeyRuleDbContext.Create(DataSource))
        {
            first.Add(KeyRuleDbContext.CreateRow(KeyRuleCase.SameTableNameWithoutRule, id));
            await first.SaveChangesAsync(ct);
        }

        await using var repeat = KeyRuleDbContext.Create(DataSource);
        repeat.Add(KeyRuleDbContext.CreateRow(KeyRuleCase.SameTableNameWithoutRule, id));

        // Act
        var save = async () => await repeat.SaveChangesTranslatingUniqueViolations(Parser, ct);
        var thrown = await save.ShouldThrow<DbUpdateException>();

        // Assert
        thrown.InnerException.ShouldBeOfType<PostgresException>().ConstraintName.ShouldBe("PK_orders");
    }

    [Fact]
    public async Task A_repeated_composite_key_of_an_owned_type_is_reported_by_its_own_rule()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.CreateVersion7();
        await using (var create = KeyRuleDbContext.Create(DataSource))
        {
            create.Add(new KeyRuleDbContext.Order { Id = id });
            await create.SaveChangesAsync(ct);
        }

        await using var first = KeyRuleDbContext.Create(DataSource);
        await using var second = KeyRuleDbContext.Create(DataSource);
        var firstOrders = await first.Set<KeyRuleDbContext.Order>().ToListAsync(ct);
        firstOrders.ShouldHaveSingleItem().Lines.Add(new KeyRuleDbContext.OrderLine { Number = 1 });
        var secondOrders = await second.Set<KeyRuleDbContext.Order>().ToListAsync(ct);
        secondOrders.ShouldHaveSingleItem().Lines.Add(new KeyRuleDbContext.OrderLine { Number = 1 });
        await first.SaveChangesAsync(ct);

        // Act
        var save = async () => await second.SaveChangesTranslatingUniqueViolations(Parser, ct);
        var thrown = await save.ShouldThrow<UniqueConstraintViolationException>();

        // Assert
        thrown.Rule.ShouldBe(KeyRuleDbContext.LineRule);
    }

    [Fact]
    public async Task A_repeat_that_violates_the_key_and_a_unique_index_is_reported_by_the_key()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.CreateVersion7();
        await using (var first = KeyRuleDbContext.Create(DataSource))
        {
            first.Add(new KeyRuleDbContext.Order { Id = id, Reference = "same" });
            await first.SaveChangesAsync(ct);
        }

        await using var repeat = KeyRuleDbContext.Create(DataSource);
        repeat.Add(new KeyRuleDbContext.Order { Id = id, Reference = "same" });

        // Act
        var save = async () => await repeat.SaveChangesTranslatingUniqueViolations(Parser, ct);
        var thrown = await save.ShouldThrow<UniqueConstraintViolationException>();

        // Assert
        thrown.Rule.ShouldBe(KeyRuleDbContext.OrderRule);
    }
}
