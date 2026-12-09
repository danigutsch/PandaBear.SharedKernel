namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One request that the fake OpenCloud received.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Target">The path and query.</param>
/// <param name="Account">The account named in the Basic credential, or <see langword="null"/>.</param>
internal sealed record FakeOpenCloudRequest(string Method, string Target, string? Account);
