using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Results;

namespace SharedKernel.Mediator.EntityFrameworkCore.Tests.Component;

/// <summary>Tests the result transaction behavior on providers other than PostgreSQL; PostgreSQL behavior is covered in the EntityFrameworkCore tests.</summary>
public sealed class ResultTransactionBehaviorTests
{
    [Fact]
    public async Task Non_relational_providers_run_the_next_handler_without_a_transaction()
    {
        // Arrange
        await using var scenario = TransactionScenario.InMemory();
        var behavior = scenario.ResultTransaction<ResultTransactionCommand>();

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
        await using var scenario = await TransactionScenario.Sqlite(TestContext.Current.CancellationToken);
        var behavior = scenario.ResultTransaction<LockingResultTransactionCommand>();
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
        scenario.DbContext.Database.CurrentTransaction.ShouldBeNull();
    }

    [Fact]
    public async Task Commands_without_declared_locks_run_in_a_transaction_on_any_relational_provider()
    {
        // Arrange
        await using var scenario = await TransactionScenario.Sqlite(TestContext.Current.CancellationToken);
        var behavior = scenario.ResultTransaction<ResultTransactionCommand>();
        var ranInTransaction = false;

        // Act
        var result = await behavior.Handle(
            new ResultTransactionCommand(),
            () =>
            {
                ranInTransaction = scenario.DbContext.Database.CurrentTransaction is not null;
                return ValueTask.FromResult(Result.Ok());
            },
            TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        ranInTransaction.ShouldBeTrue();
        scenario.DbContext.Database.CurrentTransaction.ShouldBeNull();
    }

    [Theory]
    [InlineData(true, "committed")]
    [InlineData(false, "rolled back")]
    public async Task Every_hook_of_the_outcome_runs_although_an_earlier_one_fails(bool succeeds, string expectedOutcome)
    {
        // Arrange
        List<string> outcomes = [];
        await using var scenario = await TransactionScenario.SqliteWithFailingThenWorkingHooks(outcomes, TestContext.Current.CancellationToken);
        var behavior = scenario.ResultTransaction<ResultTransactionCommand>();

        // Act
        var result = await behavior.Handle(
            new ResultTransactionCommand(),
            () => ValueTask.FromResult(succeeds ? Result.Ok() : Result.NotFound("missing")),
            TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(succeeds);
        outcomes.ShouldBe([expectedOutcome, expectedOutcome]);
    }

    [Fact]
    public async Task A_committed_result_stays_when_its_hooks_cannot_be_created()
    {
        // Arrange
        await using var scenario = await TransactionScenario.Sqlite(
            TestContext.Current.CancellationToken,
            static services => services.AddTransient<IAfterCommit<ResultTransactionCommand, Result>>(static _ => throw new InvalidOperationException("hook unavailable")));
        var behavior = scenario.ResultTransaction<ResultTransactionCommand>();

        // Act
        var result = await behavior.Handle(
            new ResultTransactionCommand(),
            static () => ValueTask.FromResult(Result.Ok()),
            TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }
}
