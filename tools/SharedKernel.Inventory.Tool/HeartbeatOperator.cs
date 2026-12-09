using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Pushes the recovery controller's heartbeat or result to a Gatus external endpoint. The token comes only from the environment variable the declaration names,
/// travels only in the <c>Authorization</c> header and is never printed. The exit code reports the delivery and nothing else: a delivered failure result exits 0,
/// an undelivered report of any kind exits 1, and no raw error text is ever printed.
/// </summary>
/// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the direct one.</param>
/// <param name="readSecret">Reads an environment variable, or <see langword="null"/> for the process environment.</param>
/// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
/// <param name="deadline">The deadline of the request, or <see langword="null"/> for ten seconds.</param>
internal sealed class HeartbeatOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null, TimeProvider? time = null, TimeSpan? deadline = null)
{
    private const string Unproven = "watchdog_delivery_unproven";
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>Pushes one report and returns the process exit code.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="service">The service that reports.</param>
    /// <param name="result"><c>success</c> or <c>failure</c> for a result, or <see langword="null"/> for the controller heartbeat.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Run(InvocationConfiguration io, string path, string service, string? result, CancellationToken ct)
    {
        HeartbeatDeclaration site;
        try
        {
            site = await HeartbeatDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        {
            await io.Error.WriteLineAsync("Invalid heartbeat declaration.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var token = SmokeSecret.Read(readSecret ?? Environment.GetEnvironmentVariable, site.TokenRef);
        var delivered = site.Services.Contains(service, StringComparer.Ordinal) && HeartbeatToken.Valid(token)
            && await HeartbeatPush.Send(openTransport, site, new(service, result), token!, deadline ?? TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
        var observed = clock.GetUtcNow().ToUnixTimeMilliseconds() / 1000.0;
        var report = new JsonObject { ["Ok"] = delivered, ["ObservedAt"] = observed };
        if (!delivered)
        {
            report["Error"] = Unproven;
        }

        await io.Output.WriteLineAsync(report.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        return delivered ? 0 : 1;
    }
}
