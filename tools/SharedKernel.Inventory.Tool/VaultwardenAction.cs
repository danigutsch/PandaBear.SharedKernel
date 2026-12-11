namespace SharedKernel.Inventory.Tool;

/// <summary>What converging one declared item needs.</summary>
internal enum VaultwardenAction
{
    /// <summary>The item matches the declaration.</summary>
    Unchanged,

    /// <summary>The item does not exist in the collection.</summary>
    Create,

    /// <summary>The item exists and differs in attributes that the site owns.</summary>
    Update,

    /// <summary>The item exists with another type; the server cannot change a type in place, so the old item moves to the trash and a new one is created.</summary>
    Replace,
}
