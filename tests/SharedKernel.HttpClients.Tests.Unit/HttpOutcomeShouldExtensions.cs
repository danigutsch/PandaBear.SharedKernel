using System.Net;
using SharedKernel.Testing;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Assertions on the outcomes and response bodies of the HTTP outcome mapper tests.</summary>
internal static class HttpOutcomeShouldExtensions
{
    /// <summary>Asserts the outcome has the kind and status code.</summary>
    /// <typeparam name="TValue">The payload type.</typeparam>
    /// <param name="outcome">The outcome.</param>
    /// <param name="kind">The expected kind.</param>
    /// <param name="statusCode">The expected status code, or <see langword="null" /> when the exchange produced none.</param>
    public static void ShouldHaveKind<TValue>(this HttpOutcome<TValue> outcome, HttpOutcomeKind kind, HttpStatusCode? statusCode)
    {
        outcome.Kind.ShouldBe(kind);
        outcome.StatusCode.ShouldBe(statusCode);
    }

    /// <summary>Asserts the outcome is the bounded timeout failure.</summary>
    /// <typeparam name="TValue">The payload type.</typeparam>
    /// <param name="outcome">The outcome.</param>
    public static void ShouldBeTimedOut<TValue>(this HttpOutcome<TValue> outcome)
    {
        outcome.ShouldHaveKind(HttpOutcomeKind.TimedOut, null);
        outcome.Message.ShouldBe("HTTP request timed out.");
    }

    /// <summary>Asserts the outcome is the bounded transport failure.</summary>
    /// <typeparam name="TValue">The payload type.</typeparam>
    /// <param name="outcome">The outcome.</param>
    public static void ShouldBeTransportFailure<TValue>(this HttpOutcome<TValue> outcome)
    {
        outcome.ShouldHaveKind(HttpOutcomeKind.TransportFailure, null);
        outcome.Message.ShouldBe("HTTP transport failed.");
    }

    /// <summary>Asserts the body was never read and has been disposed.</summary>
    /// <param name="body">The tracked response body.</param>
    public static void ShouldBeDisposedUnread(this TrackingReadStream body)
    {
        body.ReadCount.ShouldBe(0);
        body.IsDisposed.ShouldBeTrue();
    }
}
