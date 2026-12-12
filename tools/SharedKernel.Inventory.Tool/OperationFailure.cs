using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The one way to recognize a bounded failure of a native operation, such as a refused request or an unreadable answer,
/// which a command reports as not confirmed, while external cancellation still propagates.
/// </summary>
internal static class OperationFailure
{
    /// <summary>Returns whether the exception is a native, protocol or local read failure, or a timeout that the caller did not request.</summary>
    /// <param name="error">The failure.</param>
    /// <param name="ct">The caller's cancellation, which is never reported as a failure.</param>
    internal static bool Is(Exception error, CancellationToken ct)
        => error is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException
            or ArgumentException or FormatException or OverflowException or TimeoutException || (error is OperationCanceledException && !ct.IsCancellationRequested);
}
