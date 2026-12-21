using System.Text.Json;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves which failures of a native operation are reported as not confirmed, and that the caller's cancellation is not.</summary>
public sealed class OperationFailureTests
{
    [Fact]
    public void Native_protocol_and_local_read_failures_are_handled()
    {
        // Act, Assert
        foreach (var error in new Exception[] { new HttpRequestException(), new InvalidDataException(), new IOException(), new UnauthorizedAccessException(), new JsonException(),
            new InvalidOperationException(), new ArgumentException("x"), new FormatException(), new OverflowException(), new TimeoutException(), new OperationCanceledException() })
        {
            OperationFailure.Is(error, CancellationToken.None).ShouldBeTrue(error.GetType().Name);
        }

        OperationFailure.Is(new NotSupportedException(), CancellationToken.None).ShouldBeFalse();
    }

    [Fact]
    public void A_cancellation_that_the_caller_requested_is_not_handled()
    {
        // Arrange
        using var cancelled = new CancellationTokenSource();

        // Act
        cancelled.Cancel();

        // Assert
        OperationFailure.Is(new OperationCanceledException(cancelled.Token), cancelled.Token).ShouldBeFalse();
    }
}
