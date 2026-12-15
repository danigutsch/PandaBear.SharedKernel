using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharedKernel.IntegrationTesting;
using SharedKernel.Scheduling.Npgsql;
using SharedKernel.Testing.Logging;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Builds a service provider around <see cref="PostgreSqlLeasedJobRunner"/> and a scheduler, and waits for a finished run.</summary>
internal static class LeasedJobTestHost
{
    /// <summary>The name of the job that the default options declare.</summary>
    public const string JobName = "retention";

    /// <summary>The longest a test waits for a run.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>The interval at which a test polls.</summary>
    public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(25);

    /// <summary>The log event ids of the runner under test.</summary>
    public static readonly PostgreSqlLeasedJobLogEvents Events = new(new EventId(9101), new EventId(9102), new EventId(9103), new EventId(9104));

    /// <summary>Declares the single job, the log events and the short idle delay.</summary>
    /// <param name="options">The options to fill.</param>
    public static void Configure(PostgreSqlLeasedJobOptions options)
    {
        options.Jobs[JobName] = TimeSpan.FromHours(1);
        options.LogEvents = Events;
        options.IdlePollDelay = Poll;
    }

    /// <summary>Builds a provider with the runner, the scheduler, the scripted batch and an optional recording logger.</summary>
    /// <param name="scheduler">The scheduler over the test database.</param>
    /// <param name="batch">The scripted batches.</param>
    /// <param name="logger">The logger the runner writes to, or <see langword="null"/> for a new one.</param>
    /// <param name="jobs">Replacement jobs and delays, or <see langword="null"/> for the default job.</param>
    /// <returns>The provider.</returns>
    public static ServiceProvider Services(
        PostgreSqlJobScheduler scheduler,
        ScriptedBatch batch,
        RecordingLogger<PostgreSqlLeasedJobRunner>? logger = null,
        IReadOnlyDictionary<string, TimeSpan>? jobs = null)
    {
        var services = new ServiceCollection();
        services.AddMetrics();
        services.AddSingleton(scheduler);
        services.AddSingleton(batch);
        services.AddSingleton<ILogger<PostgreSqlLeasedJobRunner>>(logger ?? new RecordingLogger<PostgreSqlLeasedJobRunner>());
        services.AddPostgreSqlLeasedJobs<ScriptedBatchHandler>(options =>
        {
            Configure(options);
            if (jobs is not null)
            {
                options.Jobs.Clear();
                foreach (var (name, delay) in jobs)
                {
                    options.Jobs[name] = delay;
                }
            }
        });
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<PostgreSqlLeasedJobRunner>(provider));
        return services.BuildServiceProvider();
    }

    /// <summary>Waits until a run of the job has finished.</summary>
    /// <param name="scheduler">The scheduler over the test database.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="job">The job name.</param>
    /// <returns>The finished run.</returns>
    public static async Task<PostgreSqlScheduleRun> Completed(PostgreSqlJobScheduler scheduler, CancellationToken ct, string job = JobName)
    {
        PostgreSqlScheduleRun finished = default;
        await Eventually.Succeeds(async token =>
        {
            var page = await scheduler.ReadHistory(job, after: null, pageSize: 10, token);
            finished = page.Runs.FirstOrDefault(static run => run.FinishedAt is not null);
            finished.RunId.ShouldNotBe(Guid.Empty);
        }, Timeout, Poll, ct);
        return finished;
    }
}
