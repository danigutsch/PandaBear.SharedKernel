using System.CommandLine;
using System.Runtime.InteropServices;

namespace SharedKernel.CommandLine.Tests.Unit;

/// <summary>A command whose action a test writes, run with a signal handler that the test raises instead of the operating system.</summary>
internal sealed class SignalledCommand
{
    private Action<PosixSignalContext>? _handler;

    /// <summary>Gets whether the invocation registered a signal handler.</summary>
    public bool Registered { get; private set; }

    /// <summary>Gets whether the invocation removed its signal handler.</summary>
    public bool Unregistered { get; private set; }

    /// <summary>Gets or sets whether the action reached the end of its cleanup.</summary>
    public bool CleanedUp { get; set; }

    /// <summary>Runs the action as the root command with the given termination timeout.</summary>
    /// <param name="action">The action, which gets this command and the token of the invocation.</param>
    /// <param name="timeout">How long a signalled action may take, or <see langword="null"/> for no signal handling.</param>
    public async Task<int> Run(Func<SignalledCommand, CancellationToken, Task<int>> action, TimeSpan? timeout)
    {
        var root = new RootCommand();
        root.SetAction(async (_, ct) => await action(this, ct));
        var configuration = new InvocationConfiguration { ProcessTerminationTimeout = timeout };
        return await TerminationInvocation.Invoke(root.Parse([]), configuration, Register, TestContext.Current.CancellationToken);
    }

    /// <summary>Raises a signal on another thread, as the runtime does, and returns once the action's token is canceled.</summary>
    /// <param name="signal">The signal.</param>
    /// <param name="ct">The token of the invocation.</param>
    /// <returns>The context that the handler received.</returns>
    public PosixSignalContext Raise(PosixSignal signal, CancellationToken ct)
    {
        var context = new PosixSignalContext(signal);
        var handler = _handler ?? throw new InvalidOperationException("No signal handler is registered.");
        _ = Task.Run(() => handler(context), CancellationToken.None);
        ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
        return context;
    }

    /// <summary>Raises a signal on the calling thread and returns when the handler does.</summary>
    /// <param name="signal">The signal.</param>
    public void RaiseAndWait(PosixSignal signal)
    {
        var handler = _handler ?? throw new InvalidOperationException("No signal handler was registered.");
        handler(new PosixSignalContext(signal));
    }

    private Registration Register(Action<PosixSignalContext> handler)
    {
        _handler = handler;
        Registered = true;
        return new Registration(this);
    }

    private sealed class Registration(SignalledCommand command) : IDisposable
    {
        public void Dispose() => command.Unregistered = true;
    }
}
