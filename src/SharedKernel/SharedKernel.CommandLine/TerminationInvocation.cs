using System.CommandLine;
using System.Runtime.InteropServices;

namespace SharedKernel.CommandLine;

/// <summary>
/// Runs a parsed command line so that Ctrl+C and a termination signal cancel the command and wait for it to finish, from
/// the first statement of its action on. System.CommandLine's own handling gives up at once, with exit code 130 or 143,
/// when the signal arrives before the action has returned its task, and the process then exits while the action still
/// cleans up.
/// </summary>
public static class TerminationInvocation
{
    private const int InterruptedExitCode = 130;
    private const int TerminatedExitCode = 143;

    /// <summary>
    /// Invokes the action of <paramref name="parseResult"/>. On SIGINT or SIGTERM the action's token is canceled and the
    /// action gets <see cref="InvocationConfiguration.ProcessTerminationTimeout"/> to finish: its exit code is returned
    /// when it does, and 130 (SIGINT) or 143 (SIGTERM) when it does not. Without a timeout no signal is handled.
    /// </summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="configuration">The output and error writers, the exception handling and the termination timeout.</param>
    /// <param name="ct">Cancels the command.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static async Task<int> InvokeUntilTerminated(this ParseResult parseResult, InvocationConfiguration configuration, CancellationToken ct) =>
        await Invoke(parseResult, configuration, static handler => new SignalRegistrations(handler), ct).ConfigureAwait(false);

    /// <summary>Invokes the action with the signal handler registered by <paramref name="register"/>.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="configuration">The configuration of the invocation.</param>
    /// <param name="register">Registers the handler for SIGINT and SIGTERM until the result is disposed.</param>
    /// <param name="ct">Cancels the command.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static async Task<int> Invoke(
        ParseResult parseResult,
        InvocationConfiguration configuration,
        Func<Action<PosixSignalContext>, IDisposable> register,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(parseResult);
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.ProcessTerminationTimeout is not { } timeout)
        {
            return await parseResult.InvokeAsync(configuration, ct).ConfigureAwait(false);
        }

        // WHY: System.CommandLine registers no handler of its own, so only the handler below decides what a signal does.
        var unhandled = new InvocationConfiguration
        {
            Output = configuration.Output,
            Error = configuration.Error,
            EnableDefaultExceptionHandler = configuration.EnableDefaultExceptionHandler,
            ProcessTerminationTimeout = null,
        };
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var finished = new ManualResetEventSlim();
        var abandoned = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        // WHY: The handler needs nothing that exists only once the action runs, so a signal is handled the same way
        // before the action's first statement, during its synchronous start, and after it.
        using var registration = register(context =>
        {
            context.Cancel = true;
            try
            {
                Cancel(cancellation);
                if (!finished.Wait(timeout))
                {
                    abandoned.TrySetResult(context.Signal == PosixSignal.SIGINT ? InterruptedExitCode : TerminatedExitCode);
                }
            }
            catch (ObjectDisposedException)
            {
                // The command finished while the signal was on its way; its exit code stands.
            }
        });
        try
        {
            var invocation = parseResult.InvokeAsync(unhandled, cancellation.Token);
            var first = await Task.WhenAny(invocation, abandoned.Task).ConfigureAwait(false);
            return await first.ConfigureAwait(false);
        }
        finally
        {
            finished.Set();
        }
    }

    private static void Cancel(CancellationTokenSource cancellation)
    {
        try
        {
            cancellation.Cancel();
        }
        catch (AggregateException)
        {
            // WHY: A failing cancellation callback must not end the process from the signal thread: the action still
            // gets its time to finish and reports its own outcome.
        }
    }

    private sealed class SignalRegistrations(Action<PosixSignalContext> handler) : IDisposable
    {
        private readonly PosixSignalRegistration _interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, handler);
        private readonly PosixSignalRegistration _terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, handler);

        public void Dispose()
        {
            _interrupt.Dispose();
            _terminate.Dispose();
        }
    }
}
