namespace SharedKernel.Inventory.Tool;

/// <summary>A token that the app-token service has just created. It holds the credential, so it is never printed or logged.</summary>
/// <param name="Token">The credential.</param>
/// <param name="Created">The creation instant exactly as the service reported it.</param>
/// <param name="Expiration">The expiry instant exactly as the service reported it.</param>
internal sealed record OpenCloudMinted(string Token, string Created, string Expiration)
{
    /// <summary>Hides the credential from any accidental rendering of the record.</summary>
    public override string ToString() => nameof(OpenCloudMinted);
}
