using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One account of the in-memory Jellyfin server.</summary>
internal sealed class FakeJellyfinUser
{
    /// <summary>Gets or sets the user name.</summary>
    internal required string Name { get; set; }

    /// <summary>Gets or sets the password.</summary>
    internal required string Password { get; set; }

    /// <summary>Gets the user id.</summary>
    internal string Id { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Gets or sets the policy, which a write replaces as a whole.</summary>
    internal JsonObject Policy { get; set; } = new()
    {
        ["IsAdministrator"] = false,
        ["IsDisabled"] = false,
        ["LoginAttemptsBeforeLockout"] = -1,
        ["EnableRemoteAccess"] = true,
        ["EnableAllFolders"] = true
    };

    /// <summary>Renders the user as the API does.</summary>
    internal JsonObject ToJson() => new() { [nameof(Name)] = Name, [nameof(Id)] = Id, [nameof(Policy)] = Policy.DeepClone() };
}
