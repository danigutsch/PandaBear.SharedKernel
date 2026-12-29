namespace SharedKernel.ServiceDefaults;

/// <summary>
/// What a web host answers with <c>503 Service Unavailable</c> from the moment the host signals
/// <c>IHostApplicationLifetime.ApplicationStopping</c> until the server stops listening. Requests that are already in flight at that
/// moment are never refused.
/// </summary>
public enum StoppingRefusal
{
    /// <summary>
    /// Refuses the requests that start a long-lived connection: an <c>Upgrade</c> request such as a WebSocket handshake, an HTTP
    /// <c>CONNECT</c>, a <c>POST</c> to a path that ends with <c>/negotiate</c> (the first request of a SignalR connection, a Blazor
    /// circuit among them) and a request that accepts <c>text/event-stream</c>. Every other request is answered as before. The
    /// readiness endpoint reports <c>Unhealthy</c>; the liveness endpoint is unchanged.
    /// </summary>
    NewConnections = 0,

    /// <summary>
    /// Refuses every request, the health endpoints included, as IIS does for an application that is shutting down. Use it where
    /// whatever is in front of the host has stopped sending it traffic before the host is told to stop.
    /// </summary>
    AllRequests = 1,

    /// <summary>Refuses nothing and leaves the readiness endpoint alone.</summary>
    None = 2,
}
