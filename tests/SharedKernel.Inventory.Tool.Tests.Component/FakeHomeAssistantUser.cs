namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One account of the in-memory appliance, with the password that its local credential accepts.</summary>
internal sealed class FakeHomeAssistantUser
{
    /// <summary>Gets or sets the opaque account identifier.</summary>
    internal required string Id { get; init; }

    /// <summary>Gets or sets the display name.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the local login, or null when the account has no local credential.</summary>
    internal string? Username { get; set; }

    /// <summary>Gets or sets the password of the local credential.</summary>
    internal string? Password { get; set; }

    /// <summary>Gets or sets a value indicating whether the account is the permanent owner.</summary>
    internal bool IsOwner { get; init; }

    /// <summary>Gets or sets a value indicating whether the appliance generated the account for itself.</summary>
    internal bool IsSystem { get; init; }

    /// <summary>Gets the permission groups of the account.</summary>
    internal List<string> Groups { get; } = [];
}
