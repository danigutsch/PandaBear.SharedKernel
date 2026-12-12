using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Tests that a health report answers later probes for the configured duration, so probes do not decide how often checks run.</summary>
public sealed class HealthEndpointCacheTests
{
    private static readonly Uri Health = new("/health", UriKind.Relative);
    private static readonly Uri Alive = new("/alive", UriKind.Relative);

    [Fact]
    public async Task Without_a_cache_duration_every_probe_runs_the_checks()
    {
        // Arrange
        var check = new CountingHealthCheck();
        await using var app = await HealthCacheApplication.Start(check, new ManualTimeProvider(), cache: null);
        using var client = app.GetTestClient();

        // Act
        using var first = await client.GetAsync(Health, TestContext.Current.CancellationToken);
        using var second = await client.GetAsync(Health, TestContext.Current.CancellationToken);

        // Assert
        check.Runs.ShouldBe(2);
    }

    [Fact]
    public async Task Probes_inside_the_cache_duration_are_answered_from_one_run_and_the_next_one_runs_the_checks_again()
    {
        // Arrange
        var check = new CountingHealthCheck();
        var time = new ManualTimeProvider();
        await using var app = await HealthCacheApplication.Start(check, time, TimeSpan.FromSeconds(5));
        using var client = app.GetTestClient();

        // Act
        using var first = await client.GetAsync(Health, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(4));
        check.Status = HealthStatus.Unhealthy;
        using var cached = await client.GetAsync(Health, TestContext.Current.CancellationToken);
        var runsInsideTheDuration = check.Runs;
        time.Advance(TimeSpan.FromSeconds(1));
        using var fresh = await client.GetAsync(Health, TestContext.Current.CancellationToken);
        var freshText = await fresh.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        cached.StatusCode.ShouldBe(HttpStatusCode.OK, "the report of the first run still answers");
        cached.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue("the cache is the host's own; intermediaries still must not store the answer");
        runsInsideTheDuration.ShouldBe(1);
        fresh.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        freshText.ShouldBe("Unhealthy");
        check.Runs.ShouldBe(2);
    }

    [Fact]
    public async Task Probes_that_arrive_while_the_checks_run_wait_for_that_run()
    {
        // Arrange
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = new CountingHealthCheck { Release = release.Task };
        await using var app = await HealthCacheApplication.Start(check, new ManualTimeProvider(), TimeSpan.FromSeconds(5));
        using var client = app.GetTestClient();

        // Act
        var probes = Enumerable.Range(0, 5).Select(_ => client.GetAsync(Health, TestContext.Current.CancellationToken)).ToArray();
        release.SetResult();
        var responses = await Task.WhenAll(probes);
        var statuses = responses.Select(static response => response.StatusCode).ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        // Assert
        statuses.ShouldBe(Enumerable.Repeat(HttpStatusCode.OK, 5).ToArray());
        check.Runs.ShouldBe(1);
    }

    [Fact]
    public async Task Each_endpoint_keeps_its_own_report()
    {
        // Arrange
        var check = new CountingHealthCheck { Status = HealthStatus.Unhealthy };
        await using var app = await HealthCacheApplication.Start(check, new ManualTimeProvider(), TimeSpan.FromSeconds(5));
        using var client = app.GetTestClient();

        // Act
        using var health = await client.GetAsync(Health, TestContext.Current.CancellationToken);
        using var alive = await client.GetAsync(Alive, TestContext.Current.CancellationToken);

        // Assert
        health.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        alive.StatusCode.ShouldBe(HttpStatusCode.OK, "the liveness endpoint runs only the checks tagged live");
    }

    [Fact]
    public async Task A_failing_check_is_reported_and_its_report_is_cached_like_any_other()
    {
        // Arrange
        var check = new CountingHealthCheck { Throws = true };
        await using var app = await HealthCacheApplication.Start(check, new ManualTimeProvider(), TimeSpan.FromSeconds(5));
        using var client = app.GetTestClient();

        // Act
        using var first = await client.GetAsync(Health, TestContext.Current.CancellationToken);
        using var second = await client.GetAsync(Health, TestContext.Current.CancellationToken);
        var text = await second.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        second.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        text.ShouldBe("Unhealthy", "only the status, never the exception");
        check.Runs.ShouldBe(1);
    }
}
