using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SharedKernel.EntityFrameworkCore.Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Tests the PostgreSQL constraint-violation parser without a database: it reads the SQLSTATEs of unique and foreign-key violations with the
/// constraint and table, wherever the <see cref="PostgresException"/> sits in the inner-exception chain, and ignores every other failure.
/// </summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class NpgsqlConstraintViolationParserTests
{
    private readonly NpgsqlConstraintViolationParser parser = new();

    [Fact]
    public void A_unique_violation_reports_its_constraint_schema_and_table()
    {
        // Arrange
        var exception = new DbUpdateException("save failed", ConstraintViolationTestExceptions.Postgres(PostgresErrorCodes.UniqueViolation, "IX_customers_email", "customers"));

        // Act
        var parsed = parser.TryParse(exception, out var violation);

        // Assert
        parsed.ShouldBeTrue();
        violation.ShouldNotBeNull();
        violation.Kind.ShouldBe(ConstraintViolationKind.Unique);
        violation.ConstraintName.ShouldBe("IX_customers_email");
        violation.Schema.ShouldBe("sales");
        violation.Table.ShouldBe("customers");
        violation.Columns.ShouldBeEmpty();
    }

    [Fact]
    public void A_unique_violation_wrapped_deeper_in_the_chain_is_found()
    {
        // Arrange
        var wrapped = new InvalidOperationException("batch failed", ConstraintViolationTestExceptions.Postgres(PostgresErrorCodes.UniqueViolation, "PK_orders", "orders"));
        var exception = new DbUpdateException("save failed", wrapped);

        // Act
        var parsed = parser.TryParse(exception, out var violation);

        // Assert
        parsed.ShouldBeTrue();
        violation.ShouldNotBeNull();
        violation.Kind.ShouldBe(ConstraintViolationKind.Unique);
        violation.ConstraintName.ShouldBe("PK_orders");
    }

    [Theory]
    [InlineData(PostgresErrorCodes.ForeignKeyViolation)]
    [InlineData(PostgresErrorCodes.RestrictViolation)]
    public void A_foreign_key_violation_reports_its_constraint_schema_and_dependent_table(string sqlState)
    {
        // Arrange
        var exception = new DbUpdateException("save failed", ConstraintViolationTestExceptions.Postgres(sqlState, "FK_orders_customers_customer_id", "orders"));

        // Act
        var parsed = parser.TryParse(exception, out var violation);

        // Assert
        parsed.ShouldBeTrue();
        violation.ShouldNotBeNull();
        violation.Kind.ShouldBe(ConstraintViolationKind.ForeignKey);
        violation.ConstraintName.ShouldBe("FK_orders_customers_customer_id");
        violation.Schema.ShouldBe("sales");
        violation.Table.ShouldBe("orders");
    }

    [Theory]
    [InlineData(PostgresErrorCodes.NotNullViolation)]
    [InlineData(PostgresErrorCodes.ExclusionViolation)]
    [InlineData(PostgresErrorCodes.SerializationFailure)]
    public void Another_postgres_error_is_not_reported(string sqlState)
    {
        // Arrange
        var exception = new DbUpdateException("save failed", ConstraintViolationTestExceptions.Postgres(sqlState, "IX_customers_email", "customers"));

        // Act
        var parsed = parser.TryParse(exception, out _);

        // Assert
        parsed.ShouldBeFalse();
    }

    [Fact]
    public void A_violation_without_a_constraint_name_is_not_reported()
    {
        // Arrange
        var exception = new DbUpdateException("save failed", ConstraintViolationTestExceptions.Postgres(PostgresErrorCodes.UniqueViolation, constraintName: null, "customers"));

        // Act
        var parsed = parser.TryParse(exception, out _);

        // Assert
        parsed.ShouldBeFalse();
    }

    [Fact]
    public void A_failure_without_a_postgres_exception_is_not_reported()
    {
        // Arrange
        var exception = new DbUpdateException("save failed", new TimeoutException());

        // Act
        var parsed = parser.TryParse(exception, out _);

        // Assert
        parsed.ShouldBeFalse();
    }

    [Fact]
    public void A_null_exception_is_refused()
    {
        // Act
        Action act = () => _ = parser.TryParse(null!, out _);

        // Assert
        act.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void Registration_adds_the_parser_once_and_keeps_an_earlier_one()
    {
        // Arrange
        var services = new ServiceCollection();
        var earlier = new ServiceCollection().AddSingleton<IConstraintViolationParser, FixedTestParser>();

        // Act
        services.AddNpgsqlConstraintViolationParser().AddNpgsqlConstraintViolationParser();
        earlier.AddNpgsqlConstraintViolationParser();

        // Assert
        services.Where(descriptor => descriptor.ServiceType == typeof(IConstraintViolationParser)).ShouldHaveSingleItem()
            .ImplementationType.ShouldBe(typeof(NpgsqlConstraintViolationParser));
        earlier.Where(descriptor => descriptor.ServiceType == typeof(IConstraintViolationParser)).ShouldHaveSingleItem()
            .ImplementationType.ShouldBe(typeof(FixedTestParser));
    }
}
