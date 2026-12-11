namespace SharedKernel.Inventory.Tool;

/// <summary>The shape of a vault item that a site declares.</summary>
internal enum VaultwardenItemKind
{
    /// <summary>A login with a user name, a password and optionally a web address.</summary>
    Login,

    /// <summary>A secure note whose value lives in one hidden custom field.</summary>
    Note,
}
