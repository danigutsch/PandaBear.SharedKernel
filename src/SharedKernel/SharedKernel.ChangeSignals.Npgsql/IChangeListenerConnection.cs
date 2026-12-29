namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>
/// The one connection of the listener as its reconnect loop uses it: open and subscribe, wait for notices, close. The loop
/// decides when to do which; the implementation talks to PostgreSQL.
/// </summary>
internal interface IChangeListenerConnection : IDisposable
{
    /// <summary>Opens a new connection and subscribes it to every channel of the listener.</summary>
    /// <param name="notice">Receives the channel and the payload of each notice while <see cref="Wait"/> runs.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that ends when the connection listens on every channel.</returns>
    Task Open(Action<string, string> notice, CancellationToken ct);

    /// <summary>Waits on the open connection until a notice arrives or the timeout passes. Neither is a failure.</summary>
    /// <param name="timeout">The longest time to wait.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that fails when the connection is lost.</returns>
    Task Wait(TimeSpan timeout, CancellationToken ct);

    /// <summary>Closes the connection that <see cref="Open"/> opened, if any, also after a failure of <see cref="Open"/>.</summary>
    /// <returns>A task that ends when the connection is closed.</returns>
    ValueTask Close();
}
