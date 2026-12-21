namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins that a DNS administration request which never answers ends at its deadline instead of waiting forever.</summary>
public sealed class RequestDeadlineTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromMilliseconds(100);

    [Fact]
    public async Task A_metrics_read_that_never_answers_is_a_refusal_once_the_deadline_passes()
    {
        // Arrange
        using var handler = new HangingHandler();
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/"), Timeout = Timeout.InfiniteTimeSpan };

        var clock = System.Diagnostics.Stopwatch.StartNew();

        // Act
        var reads = await new MetricsTokenProbe(http, Deadline).ReadsMetrics("fixture-token", TestContext.Current.CancellationToken);

        // Assert
        reads.ShouldBeFalse();
        var prompt = clock.Elapsed < TimeSpan.FromSeconds(10);
        prompt.ShouldBeTrue("the injected deadline, not the twenty second default, ended the read");
    }

    [Fact]
    public async Task A_privileged_probe_that_never_answers_is_surfaced_once_the_deadline_passes()
    {
        // Arrange
        using var handler = new HangingHandler();
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/"), Timeout = Timeout.InfiniteTimeSpan };

        var clock = System.Diagnostics.Stopwatch.StartNew();

        // Act
        Func<Task> probe = async () => await new MetricsTokenProbe(http, Deadline).ReachesPrivileged("fixture-token", TestContext.Current.CancellationToken);

        // Assert
        await probe.ShouldThrow<TaskCanceledException>();
        var prompt = clock.Elapsed < TimeSpan.FromSeconds(10);
        prompt.ShouldBeTrue("the injected deadline, not the twenty second default, ended the probe");
    }

    [Fact]
    public async Task A_login_that_never_answers_is_surfaced_once_the_deadline_passes()
    {
        // Arrange
        using var handler = new HangingHandler();
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/"), Timeout = Timeout.InfiniteTimeSpan };

        // Act
        Func<Task> login = async () => await new TechnitiumConnection(http, Deadline).Login("admin", "candidate", false, TestContext.Current.CancellationToken);

        // Assert
        await login.ShouldThrow<TaskCanceledException>();
    }

    [Fact]
    public async Task A_password_change_that_never_answers_is_surfaced_once_the_deadline_passes()
    {
        // Arrange
        using var handler = new HangingHandler();
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/"), Timeout = Timeout.InfiniteTimeSpan };

        // Act
        Func<Task> change = async () => await new TechnitiumConnection(http, Deadline).ChangePassword("session", "current", "replacement", TestContext.Current.CancellationToken);

        // Assert
        await change.ShouldThrow<TaskCanceledException>();
    }
}
