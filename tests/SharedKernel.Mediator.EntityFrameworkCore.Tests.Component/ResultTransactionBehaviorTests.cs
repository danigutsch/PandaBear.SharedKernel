using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SharedKernel.Results;

namespace SharedKernel.Mediator.EntityFrameworkCore.Tests.Component;

/// <summary>Tests the result transaction behavior on providers other than PostgreSQL; PostgreSQL behavior is covered in the EntityFrameworkCore tests.</summary>
public sealed class ResultTransactionBehaviorTests
{
    [Fact]
    public async Task Non_relational_providers_run_the_next_handler_without_a_transaction()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        await using var dbContext = new TestDbContext(options);
        await using var provider = new ServiceCollection().BuildServiceProvider();
        var behavior = new ResultTransactionBehavior<ResultTransactionCommand, Result>(
            dbContext,
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger.Instance);

        // Act
        var result = await behavior.Handle(
            new ResultTransactionCommand(),
            () => ValueTask.FromResult(Result.NotFound("missing")),
            TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Declared_locks_are_refused_on_a_relational_provider_without_them()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var dbContext = new TestDbContext(options);
        await dbContext.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var provider = new ServiceCollection().BuildServiceProvider();
        var behavior = new ResultTransactionBehavior<LockingResultTransactionCommand, Result>(
            dbContext,
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger.Instance);
        var handled = false;

        // Act
        var exception = await Record.ExceptionAsync(async () => await behavior.Handle(
            new LockingResultTransactionCommand(),
            () =>
            {
                handled = true;
                return ValueTask.FromResult(Result.Ok());
            },
            TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe("Declared transaction locks require the Npgsql provider.");
        handled.ShouldBeFalse();
        dbContext.Database.CurrentTransaction.ShouldBeNull();
    }

    [Fact]
    public async Task Commands_without_declared_locks_run_in_a_transaction_on_any_relational_provider()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var dbContext = new TestDbContext(options);
        await dbContext.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var provider = new ServiceCollection().BuildServiceProvider();
        var behavior = new ResultTransactionBehavior<ResultTransactionCommand, Result>(
            dbContext,
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger.Instance);
        var ranInTransaction = false;

        // Act
        var result = await behavior.Handle(
            new ResultTransactionCommand(),
            () =>
            {
                ranInTransaction = dbContext.Database.CurrentTransaction is not null;
                return ValueTask.FromResult(Result.Ok());
            },
            TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        ranInTransaction.ShouldBeTrue();
        dbContext.Database.CurrentTransaction.ShouldBeNull();
    }
}
