namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins which transport failures the metrics probe treats as a refusal and which it surfaces.</summary>
public sealed class MetricsTokenProbeFailureTests
{
    [Fact]
    public async Task A_transport_fault_on_the_metrics_read_is_a_refusal()
    {
        // Arrange
        using var handler = new ThrowingHandler(new HttpRequestException("down"));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        var reads = await new MetricsTokenProbe(http).ReadsMetrics("fixture-token", TestContext.Current.CancellationToken);

        // Assert
        reads.ShouldBeFalse();
    }

    [Fact]
    public async Task A_failure_that_is_not_a_transport_fault_is_surfaced_rather_than_read_as_a_refusal()
    {
        // Arrange
        using var handler = new ThrowingHandler(new InvalidDataException("unexpected"));
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };

        // Act
        Func<Task> read = async () => await new MetricsTokenProbe(http).ReadsMetrics("fixture-token", TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task A_cancellation_requested_by_the_caller_is_surfaced_rather_than_read_as_a_refusal()
    {
        // Arrange
        using var handler = new ThrowingHandler(new OperationCanceledException());
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://dns-admin.example.test:5380/") };
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        // Act
        Func<Task> read = async () => await new MetricsTokenProbe(http).ReadsMetrics("fixture-token", cancelled.Token);

        // Assert
        await read.ShouldThrow<TaskCanceledException>();
    }
}
