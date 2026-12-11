namespace SharedKernel.Inventory.Tool;

/// <summary>The privilege a Home Assistant command needs, which fixes both the declared account it signs in with and the privilege check.</summary>
internal enum HomeAssistantRole
{
    /// <summary>The permanent owner, required only where upstream demands it: creating a local credential and resetting a password for another account.</summary>
    Owner,

    /// <summary>A declared administrator who is not the owner, for every command that upstream restricts to administrators.</summary>
    Administrator,

    /// <summary>A declared ordinary account that is neither owner nor administrator, for read-only commands that upstream does not restrict.</summary>
    Reader
}
