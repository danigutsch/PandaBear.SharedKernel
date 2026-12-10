namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One request that reached the in-memory Authentik, with the headers the break-glass check controls.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Path">The path and query.</param>
/// <param name="Cookie">The Cookie header, or null when none was sent.</param>
/// <param name="Accept">The Accept header, or null when none was sent.</param>
/// <param name="Csrf">The CSRF header, or null when none was sent.</param>
internal sealed record AuthentikExchange(string Method, string Path, string? Cookie, string? Accept, string? Csrf);
