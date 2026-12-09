namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One request that reached a fake Technitium server.</summary>
/// <param name="Path">The API path after <c>/api/</c>.</param>
/// <param name="Method">The HTTP method.</param>
/// <param name="Form">The decoded form fields.</param>
/// <param name="Bearer">The bearer value, or <see langword="null"/>.</param>
/// <param name="Url">The absolute request URL.</param>
internal sealed record TechnitiumRequest(string Path, string Method, IReadOnlyDictionary<string, string> Form, string? Bearer, string Url);
