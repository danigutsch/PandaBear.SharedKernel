namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One token held by the fake app-token service.</summary>
/// <param name="Id">The identifier that lists and deletes use.</param>
/// <param name="Credential">The secret that authenticates; the service never lists it.</param>
/// <param name="User">The account that owns the token.</param>
/// <param name="Created">The creation instant text.</param>
/// <param name="Expiration">The expiry instant text.</param>
internal sealed record FakeAppToken(string Id, string Credential, string User, string Created, string Expiration);
