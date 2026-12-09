namespace SharedKernel.Inventory.Tool;

/// <summary>One entry of an account's token list. The identifier names the token for deletion and is not a credential.</summary>
/// <param name="Id">The identifier that a delete takes.</param>
/// <param name="Created">The creation instant exactly as the service reported it.</param>
/// <param name="Expiration">The expiry instant exactly as the service reported it.</param>
internal sealed record OpenCloudTokenEntry(string Id, string Created, string Expiration);
