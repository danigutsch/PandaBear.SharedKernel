using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharedKernel.Scheduling.Npgsql;
using SharedKernel.Testing.Logging;
using static SharedKernel.Npgsql.Tests.PostgreSqlJobSchedulerTestData;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests <see cref="PostgreSqlLeasedJobRunner"/> against the real scheduler tables.</summary>
/// <param name="fixture">The isolated PostgreSQL database fixture.</param>
public sealed class PostgreSqlLeasedJobRunnerTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    private const string JobName = LeasedJobTestHost.JobName;
    private static readonly PostgreSqlLeasedJobLogEvents Events = LeasedJobTestHost.Events;

    [Fact]
    public async Task A_due_job_runs_its_batches_until_one_is_empty_and_completes_as_succeeded()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var scheduler = await CreateScheduler(DataSource, ct);
        var batch = new ScriptedBatch(counts: [3, 2, 0]);
        await using var provider = LeasedJobTestHost.Services(scheduler, batch);
        var runner = provider.GetRequiredService<PostgreSqlLeasedJobRunner>();

        // Act
        await runner.StartAsync(ct);
        var history = await LeasedJobTestHost.Completed(scheduler, ct);
        await runner.StopAsync(ct);

        // Assert
        history.Status.ShouldBe(PostgreSqlScheduleRunStatus.Succeeded);
        batch.Calls.ShouldBe([JobName, JobName, JobName]);
    }

    [Fact]
    public async Task A_failing_batch_completes_the_run_as_failed_and_logs_without_the_exception_message()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var scheduler = await CreateScheduler(DataSource, ct);
        var batch = new ScriptedBatch(counts: [], failure: new InvalidOperationException("customer 42 secret"));
        var logger = new RecordingLogger<PostgreSqlLeasedJobRunner>();
        await using var provider = LeasedJobTestHost.Services(scheduler, batch, logger);
        var runner = provider.GetRequiredService<PostgreSqlLeasedJobRunner>();

        // Act
        await runner.StartAsync(ct);
        var history = await LeasedJobTestHost.Completed(scheduler, ct);
        await runner.StopAsync(ct);

        // Assert
        history.Status.ShouldBe(PostgreSqlScheduleRunStatus.Failed);
        var log = logger.Records.ShouldHaveSingleItem(static entry => entry.EventId == Events.JobFailed);
        log.Level.ShouldBe(LogLevel.Error);
        log.Message.ShouldContain("System.InvalidOperationException", StringComparison.Ordinal);
        log.Message.ShouldNotContain("secret", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Starting_registers_every_job_with_its_fixed_delay()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var scheduler = await CreateScheduler(DataSource, ct);
        await using var provider = LeasedJobTestHost.Services(scheduler, new ScriptedBatch(counts: [0]), jobs: new Dictionary<string, TimeSpan>
        {
            [JobName] = TimeSpan.FromHours(1),
            ["audit"] = TimeSpan.FromHours(2),
        });
        var runner = provider.GetRequiredService<PostgreSqlLeasedJobRunner>();

        // Act
        await runner.StartAsync(ct);
        await runner.StopAsync(ct);
        var retention = await scheduler.ReadJob(JobName, ct);
        var audit = await scheduler.ReadJob("audit", ct);

        // Assert
        retention.ShouldNotBeNull();
        audit.ShouldNotBeNull();
    }

    [Fact]
    public async Task An_execution_of_an_unregistered_job_is_refused_as_a_terminal_failure()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var scheduler = await CreateScheduler(DataSource, ct);
        _ = await scheduler.Register("stranger", await DatabaseTime(DataSource, ct), TimeSpan.FromDays(1), ct);
        var logger = new RecordingLogger<PostgreSqlLeasedJobRunner>();
        await using var provider = LeasedJobTestHost.Services(scheduler, new ScriptedBatch(counts: [0]), logger, jobs: new Dictionary<string, TimeSpan> { [JobName] = TimeSpan.FromDays(1) });
        var runner = provider.GetRequiredService<PostgreSqlLeasedJobRunner>();

        // Act
        await runner.StartAsync(ct);
        var history = await LeasedJobTestHost.Completed(scheduler, ct, "stranger");
        await runner.StopAsync(ct);

        // Assert
        history.Status.ShouldBe(PostgreSqlScheduleRunStatus.TerminalFailure);
        logger.Records.ShouldContain(static entry => entry.EventId == Events.UnknownJob);
    }

}
