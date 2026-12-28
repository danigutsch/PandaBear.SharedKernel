using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests the base class of design-time context factories: where the connection string comes from and what a missing one reports.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CapabilityName, "DesignTimeDbContextFactory")]
public sealed class DesignTimeDbContextFactoryTests
{
    private const string ConnectionString = "Host=design-time.test;Database=orders;Username=tool";

    [Fact]
    public void Creates_the_context_with_the_connection_string_of_the_named_environment_variable()
    {
        // Arrange
        var name = $"design-time-{Guid.NewGuid():N}";
        using var variable = new EnvironmentVariableScope("ConnectionStrings__" + name, ConnectionString);
        var factory = new DesignTimeTestDbContextFactory(name);

        // Act
        using var context = factory.CreateDbContext([]);

        // Assert
        context.Database.GetConnectionString().ShouldBe(ConnectionString);
        context.Database.ProviderName.ShouldBe("Npgsql.EntityFrameworkCore.PostgreSQL");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reports_the_variable_to_set_when_no_connection_string_is_set(string? value)
    {
        // Arrange
        var name = $"design-time-{Guid.NewGuid():N}";
        using var variable = new EnvironmentVariableScope("ConnectionStrings__" + name, value);
        var factory = new DesignTimeTestDbContextFactory(name);
        Action create = () => factory.CreateDbContext([]);

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(
            $"No connection string is set to create 'DesignTimeTestDbContext' at design time. Set it in the environment variable 'ConnectionStrings__{name}'.");
    }

    [Fact]
    public void Reads_the_connection_string_from_an_overridden_source()
    {
        // Arrange
        var factory = new ArgumentDesignTimeTestDbContextFactory();

        // Act
        using var context = factory.CreateDbContext([ConnectionString]);

        // Assert
        context.Database.GetConnectionString().ShouldBe(ConnectionString);
    }

    [Fact]
    public void Names_the_overridden_source_when_no_connection_string_is_set()
    {
        // Arrange
        var factory = new ArgumentDesignTimeTestDbContextFactory();
        Action create = () => factory.CreateDbContext([]);

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(
            "No connection string is set to create 'DesignTimeTestDbContext' at design time. Set it in the first argument after '--'.");
    }

    [Fact]
    public void Rejects_missing_arguments()
    {
        // Arrange
        var factory = new ArgumentDesignTimeTestDbContextFactory();
        Action create = () => factory.CreateDbContext(null!);

        // Act
        var exception = create.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("args");
    }
}
