using System.Globalization;
using SharedKernel.Results;

namespace SharedKernel.Idempotency;

/// <summary>
/// Runs a command at most once per idempotency operation and replays its stored outcome to repeated requests.
/// </summary>
/// <remarks>
/// <para>
/// The runner claims the operation through <see cref="IIdempotencyStore.TryStart(IdempotencyOperation, DateTimeOffset, TimeSpan?, string?, CancellationToken)" />.
/// The store's unique claim decides concurrent first use: one caller runs the command and every other caller gets a
/// <see cref="ResultErrorCodes.ConcurrencyConflict" /> failure and retries later. There are no locks.
/// </para>
/// <para>
/// After a successful command the runner stores <c>{requestFingerprint}:{value}</c> as the result fingerprint through
/// <see cref="IIdempotencyStore.Complete(IdempotencyOperation, DateTimeOffset, string?, CancellationToken)" />. Let the
/// command stage its changes in the unit of work the store saves, or run the runner inside the caller's transaction, so the
/// changes and the completion commit together. A failed command or an exception leaves the claim started: the caller's
/// rollback removes it, otherwise the key reports in progress until <see cref="ProcessingTimeout" /> passes and a retry
/// claims it again.
/// </para>
/// </remarks>
/// <param name="store">The store that claims and completes operations.</param>
/// <param name="timeProvider">The clock for claim and completion times.</param>
public sealed class IdempotentCommandRunner(IIdempotencyStore store, TimeProvider timeProvider)
{
    private const char OutcomeSeparator = ':';

    /// <summary>
    /// Gets how long a started claim blocks other callers before a retry may claim the operation again; five minutes by default.
    /// </summary>
    public TimeSpan ProcessingTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Runs <paramref name="command" /> once for <paramref name="operation" />, or replays the outcome stored by an earlier run.
    /// </summary>
    /// <typeparam name="T">The success value, stored in invariant-culture text and parsed back on replay.</typeparam>
    /// <param name="operation">The idempotency scope and the caller's key.</param>
    /// <param name="requestFingerprint">
    /// A privacy-safe fingerprint of the request inputs that must match for a replay, such as a hex digest; it must not be
    /// blank or contain <c>:</c>.
    /// </param>
    /// <param name="retentionOwner">The opaque owner key recorded on the entry for retention, or <see langword="null" />.</param>
    /// <param name="command">The command to run when this call claims the operation.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The command's result on first use; the stored value as <see cref="ResultStatus.Ok" /> when the same request repeats;
    /// a <see cref="ResultErrorCodes.Conflict" /> failure when the key was used for a different request; or a
    /// <see cref="ResultErrorCodes.ConcurrencyConflict" /> failure while another caller holds the claim.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="operation" /> has no scope or key, or <paramref name="requestFingerprint" /> is blank or contains <c>:</c>.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="command" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="ProcessingTimeout" /> is not positive.</exception>
    public async ValueTask<Result<T>> Execute<T>(
        IdempotencyOperation operation,
        string requestFingerprint,
        string? retentionOwner,
        Func<CancellationToken, ValueTask<Result<T>>> command,
        CancellationToken ct)
        where T : notnull, IParsable<T>, IFormattable
    {
        if (operation.Scope == default || operation.Key == default)
        {
            throw new ArgumentException("The idempotency operation must have a scope and a key.", nameof(operation));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(requestFingerprint);
        if (requestFingerprint.Contains(OutcomeSeparator, StringComparison.Ordinal))
        {
            throw new ArgumentException($"The request fingerprint must not contain '{OutcomeSeparator}'.", nameof(requestFingerprint));
        }

        ArgumentNullException.ThrowIfNull(command);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ProcessingTimeout, TimeSpan.Zero);

        var start = await store.TryStart(operation, timeProvider.GetUtcNow(), ProcessingTimeout, retentionOwner, ct)
            .ConfigureAwait(false);
        if (!start.Started)
        {
            return Replay<T>(start.ExistingEntry, requestFingerprint);
        }

        var result = await command(ct).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            var outcome = string.Concat(
                requestFingerprint, OutcomeSeparator.ToString(), result.Value.ToString(format: null, CultureInfo.InvariantCulture));
            await store.Complete(operation, timeProvider.GetUtcNow(), outcome, ct).ConfigureAwait(false);
        }

        return result;
    }

    private static Result<T> Replay<T>(IdempotencyEntry? entry, string requestFingerprint)
        where T : notnull, IParsable<T>, IFormattable
    {
        if (entry is not { State: IdempotencyEntryState.Completed })
        {
            return Result<T>.FromError(new ResultError(
                "Another request with this idempotency key is still in progress; retry later.",
                ResultErrorCodes.ConcurrencyConflict));
        }

        var outcome = entry.ResultFingerprint;
        if (outcome is not null
            && outcome.Length > requestFingerprint.Length
            && outcome[requestFingerprint.Length] == OutcomeSeparator
            && outcome.StartsWith(requestFingerprint, StringComparison.Ordinal)
            && T.TryParse(outcome[(requestFingerprint.Length + 1)..], CultureInfo.InvariantCulture, out var value))
        {
            return Result.Ok(value);
        }

        return Result.Conflict<T>("The idempotency key was already used for a different request.");
    }
}
