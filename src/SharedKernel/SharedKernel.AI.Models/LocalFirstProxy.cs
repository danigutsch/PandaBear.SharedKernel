using System.Net;

namespace SharedKernel.AI.Models;

/// <summary>Uses the proxy of the system, except for addresses on this machine. .NET does not make that exception by itself.</summary>
/// <param name="system">The proxy of the system.</param>
internal sealed class LocalFirstProxy(IWebProxy system) : IWebProxy
{
    /// <inheritdoc />
    public ICredentials? Credentials
    {
        get => system.Credentials;
        set => system.Credentials = value;
    }

    /// <inheritdoc />
    public Uri? GetProxy(Uri destination) => IsBypassed(destination) ? null : system.GetProxy(destination);

    /// <inheritdoc />
    public bool IsBypassed(Uri host) => host.IsLoopback || system.IsBypassed(host);
}
