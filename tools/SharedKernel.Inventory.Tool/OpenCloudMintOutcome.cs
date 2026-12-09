namespace SharedKernel.Inventory.Tool;

/// <summary>The result of one impersonated mint: the token, or the reason there is none.</summary>
/// <param name="Token">The new token, or <see langword="null"/> when the mint failed.</param>
/// <param name="Failure">The failure to report, or <see langword="null"/> when a token was minted and the switch is back off.</param>
internal sealed record OpenCloudMintOutcome(OpenCloudMinted? Token, string? Failure)
{
    /// <summary>Creates a failed outcome.</summary>
    internal static OpenCloudMintOutcome Failed(string reason) => new(null, reason);
}
