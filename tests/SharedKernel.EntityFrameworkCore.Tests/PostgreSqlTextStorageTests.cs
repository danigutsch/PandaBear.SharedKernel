using Npgsql;
using SharedKernel.PostgreSql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Stores text in PostgreSQL before and after the cleanup of <see cref="PostgreSqlText"/>.</summary>
/// <param name="fixture">Shared PostgreSQL fixture that supplies the isolated database.</param>
[Trait(TestTraitNames.ScopeName, "integration")]
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
[Trait(TestTraitNames.CapabilityName, "PostgreSqlText")]
public sealed class PostgreSqlTextStorageTests(PostgreSqlFixture fixture)
{
    private const string Unstorable = "tool\0 output \uD83D\uDE00 half \uD83D end";

    [Fact]
    public async Task PostgreSQL_stores_cleaned_text_and_returns_it_unchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await fixture.CreateIsolatedDatabase(ct);
        await using var dataSource = database.CreateDataSource(nameof(PostgreSqlTextStorageTests));
        var cleaned = PostgreSqlText.ToStorable(Unstorable);
        await using var command = dataSource.CreateCommand("select $1::text");
        command.Parameters.AddWithValue(cleaned);

        // Act
        var stored = await command.ExecuteScalarAsync(ct);

        // Assert
        stored.ShouldBe("tool output \uD83D\uDE00 half \uFFFD end");
        stored.ShouldBe(cleaned);
    }

    [Fact]
    public async Task PostgreSQL_refuses_a_nul_character_without_the_cleanup()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await fixture.CreateIsolatedDatabase(ct);
        await using var dataSource = database.CreateDataSource(nameof(PostgreSqlTextStorageTests));
        await using var command = dataSource.CreateCommand("select $1::text");
        command.Parameters.AddWithValue("tool\0 output");

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<PostgresException>(async () => await command.ExecuteScalarAsync(ct));

        // Assert
        exception.SqlState.ShouldBe(PostgresErrorCodes.CharacterNotInRepertoire);
    }
}
