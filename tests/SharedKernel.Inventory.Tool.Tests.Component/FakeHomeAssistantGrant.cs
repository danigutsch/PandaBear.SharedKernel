namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One login grant that the in-memory appliance issued.</summary>
/// <param name="Access">The bearer token.</param>
/// <param name="Refresh">The refresh token that revokes the grant.</param>
/// <param name="User">The account that the grant belongs to.</param>
internal sealed record FakeHomeAssistantGrant(string Access, string Refresh, FakeHomeAssistantUser User)
{
    /// <summary>Gets or sets a value indicating whether the grant was revoked.</summary>
    internal bool Revoked { get; set; }
}
