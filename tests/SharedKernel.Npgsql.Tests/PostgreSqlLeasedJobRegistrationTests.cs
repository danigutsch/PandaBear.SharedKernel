using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Scheduling.Npgsql;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests the registration and option checks of <see cref="PostgreSqlLeasedJobRunner"/>, which need no database.</summary>
public sealed class PostgreSqlLeasedJobRegistrationTests
{
    private const string JobName = LeasedJobTestHost.JobName;
    private static readonly PostgreSqlLeasedJobLogEvents Events = LeasedJobTestHost.Events;

    [Fact]
    public void Options_without_jobs_or_log_events_are_rejected()
    {
        // Arrange
        var services = new ServiceCollection();
        Action noJobs = () => services.AddPostgreSqlLeasedJobs<ScriptedBatchHandler>(options => options.LogEvents = Events);
        Action noEvents = () => new ServiceCollection().AddPostgreSqlLeasedJobs<ScriptedBatchHandler>(options => options.Jobs[JobName] = TimeSpan.FromHours(1));

        // Act
        var jobs = noJobs.ShouldThrow<ArgumentException>();
        var events = noEvents.ShouldThrow<ArgumentException>();

        // Assert
        jobs.ParamName.ShouldBe("Jobs");
        events.ParamName.ShouldBe("LogEvents");
    }

    [Theory]
    [InlineData(-1, 120, 30, 5, "Slots")]
    [InlineData(1, 30, 30, 5, "RenewalInterval")]
    [InlineData(1, 120, 30, 0, "LeaseDuration")]
    public void Timings_that_cannot_work_are_rejected(int slots, int leaseSeconds, int renewSeconds, int idleSeconds, string parameter)
    {
        // Arrange
        Action register = () => new ServiceCollection().AddPostgreSqlLeasedJobs<ScriptedBatchHandler>(options =>
        {
            options.Jobs[JobName] = TimeSpan.FromHours(1);
            options.LogEvents = Events;
            options.Slots = slots;
            options.LeaseDuration = TimeSpan.FromSeconds(leaseSeconds);
            options.RenewalInterval = TimeSpan.FromSeconds(renewSeconds);
            options.IdlePollDelay = TimeSpan.FromSeconds(idleSeconds);
        });

        // Act
        var failure = register.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        failure.ParamName.ShouldBe(parameter);
    }

    [Fact]
    public void The_runner_cannot_be_registered_twice()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddPostgreSqlLeasedJobs<ScriptedBatchHandler>(LeasedJobTestHost.Configure);
        Action again = () => services.AddPostgreSqlLeasedJobs<ScriptedBatchHandler>(LeasedJobTestHost.Configure);

        // Act
        var failure = again.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("already registered", StringComparison.Ordinal);
    }
}
