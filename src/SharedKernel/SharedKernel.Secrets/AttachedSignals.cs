using System.Runtime.InteropServices;

namespace SharedKernel.Secrets;

/// <summary>
/// Hears the signals that would end this process while a program that ends gracefully runs. SIGHUP and SIGQUIT cancel <see cref="Token"/> instead, so that the
/// program is not left behind. SIGINT and SIGTERM are canceled by the caller, whose token this one follows.
/// </summary>
internal sealed class AttachedSignals : IDisposable
{
    private readonly CancellationTokenSource _ended;
    private readonly PosixSignalRegistration? _interrupt;
    private readonly PosixSignalRegistration? _quit;
    private readonly PosixSignalRegistration? _hangUp;

    // WHY: The token does not tell which signal canceled it, and a handler that runs after the one that cancels still has to be heard.
    private readonly TaskCompletionSource _delivered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Starts to listen when the program ends gracefully.</summary>
    public AttachedSignals(bool endsGracefully, CancellationToken cancellationToken)
    {
        _ended = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (endsGracefully)
        {
            _interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, _ => _delivered.TrySetResult());
            _quit = PosixSignalRegistration.Create(PosixSignal.SIGQUIT, context =>
            {
                _delivered.TrySetResult();
                End(context);
            });
            _hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, End);
        }
    }

    /// <summary>Gets the token of the caller, which SIGHUP and SIGQUIT cancel too.</summary>
    public CancellationToken Token => _ended.Token;

    /// <summary>Gets a task that ends after SIGINT or SIGQUIT, which the terminal delivers to the program itself.</summary>
    public Task DeliveredByTerminal => _delivered.Task;

    /// <inheritdoc />
    public void Dispose()
    {
        _interrupt?.Dispose();
        _quit?.Dispose();
        _hangUp?.Dispose();
        _ended.Dispose();
    }

    private void End(PosixSignalContext context)
    {
        context.Cancel = true;
        try
        {
            // WHY: Cancel would continue the run inside this handler.
            _ = _ended.CancelAsync();
        }
        catch (ObjectDisposedException)
        {
            // WHY: The program ended while the signal arrived, so this process ends too.
        }
    }
}
