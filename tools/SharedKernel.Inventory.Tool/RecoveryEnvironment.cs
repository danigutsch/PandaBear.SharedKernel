using System.Net;

namespace SharedKernel.Inventory.Tool;

/// <summary>What a recovery run needs from the machine: the transport, the credentials, the clock and the wait, each replaceable so that a test touches none of them.</summary>
/// <param name="OpenTransport">Opens the transport for an origin and an optional pinned address.</param>
/// <param name="ReadSecret">Reads a named credential from the environment or the credentials document.</param>
/// <param name="Time">The clock.</param>
/// <param name="Delay">Waits.</param>
/// <param name="Seconds">The deadline of each request.</param>
internal sealed record RecoveryEnvironment(Func<Uri, IPAddress?, HttpMessageHandler> OpenTransport, Func<string, string?> ReadSecret, TimeProvider Time, Func<TimeSpan, CancellationToken, Task> Delay, double Seconds)
{
    /// <summary>Opens a session on one origin, runs a check with it and disposes the transport.</summary>
    internal async Task<IReadOnlyList<SmokeVerdict>> Use(Uri server, IPAddress? address, Func<RecoverySession, Task<IReadOnlyList<SmokeVerdict>>> run)
    {
        using var handler = OpenTransport(server, address);
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        return await run(new RecoverySession(new(http, TimeSpan.FromSeconds(Seconds), "inventory-recovery-verify", 1_048_576), server)).ConfigureAwait(false);
    }

    /// <summary>Returns a failing verdict naming the first variable that is not set, or <see langword="null"/> when all are.</summary>
    /// <param name="credentials">Each variable name with the value that was read.</param>
    internal static SmokeVerdict? Missing(params (string Reference, string? Value)[] credentials)
        => credentials.FirstOrDefault(static credential => credential.Value is null) is { Reference: { } name }
            ? SmokeVerdict.Fail($"UNPROVEN: nothing was read: the variable {name} is not set or is a placeholder")
            : null;
}
