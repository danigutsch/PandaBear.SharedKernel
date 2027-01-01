namespace SharedKernel.Testing.Tests;

/// <summary>Tests the stream that holds asynchronous reads until it is released and counts the bytes it served.</summary>
[TestScope(TestScope.Unit)]
public sealed class GatedCountingReadStreamTests
{
    private static readonly TimeSpan FailureGuard = TimeSpan.FromSeconds(10);

    [Fact]
    public static async Task Gated_counting_read_stream_holds_a_read_until_released_and_counts_its_bytes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var stream = new GatedCountingReadStream([1, 2, 3]);
        var buffer = new byte[4];

        // Act
        var read = stream.ReadAsync(buffer.AsMemory(), ct).AsTask();
        await stream.ReadStarted.WaitAsync(FailureGuard, ct);
        var completedBeforeRelease = read.IsCompleted;
        var bytesBeforeRelease = stream.BytesRead;
        stream.Release();
        var count = await read.WaitAsync(FailureGuard, ct);

        // Assert
        completedBeforeRelease.ShouldBeFalse();
        bytesBeforeRelease.ShouldBe(0);
        count.ShouldBe(3);
        buffer.ShouldBe(new byte[] { 1, 2, 3, 0 });
        stream.BytesRead.ShouldBe(3);
    }

    [Fact]
    public static async Task Gated_counting_read_stream_holds_a_read_into_an_array_segment_until_released()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var stream = new GatedCountingReadStream([1, 2, 3]);
        var buffer = new byte[4];

        // Act
        var read = stream.ReadAsync(buffer, 1, 2, ct);
        await stream.ReadStarted.WaitAsync(FailureGuard, ct);
        var completedBeforeRelease = read.IsCompleted;
        stream.Release();
        var count = await read.WaitAsync(FailureGuard, ct);

        // Assert
        completedBeforeRelease.ShouldBeFalse();
        count.ShouldBe(2);
        buffer.ShouldBe(new byte[] { 0, 1, 2, 0 });
        stream.BytesRead.ShouldBe(2);
        stream.Position.ShouldBe(2);
    }

    [Fact]
    public static async Task Gated_counting_read_stream_cancels_a_held_read()
    {
        // Arrange
        using var stream = new GatedCountingReadStream([1, 2, 3]);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var read = stream.ReadAsync(new byte[4].AsMemory(), cancellation.Token).AsTask();
        await stream.ReadStarted.WaitAsync(FailureGuard, TestContext.Current.CancellationToken);

        // Act
        await cancellation.CancelAsync();

        // Assert
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>(async () => await read.WaitAsync(FailureGuard, TestContext.Current.CancellationToken));
        stream.BytesRead.ShouldBe(0);
    }
}
