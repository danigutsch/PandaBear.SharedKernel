namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One request that reached the fake Gatus server.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Url">The absolute request URL.</param>
/// <param name="Authorization">The authorization header value, or <see langword="null"/>.</param>
/// <param name="ContentLength">The length of the request body.</param>
internal sealed record GatusRequest(string Method, string Url, string? Authorization, long ContentLength);
