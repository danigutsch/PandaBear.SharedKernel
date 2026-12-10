namespace SharedKernel.Inventory.Tool;

/// <summary>What asking a registry for the digest of a tag came to.</summary>
internal enum RegistryOutcome
{
    /// <summary>The registry served a usable digest.</summary>
    Served,

    /// <summary>The registry answered that the tag does not exist (404 or 410).</summary>
    Gone,

    /// <summary>The registry refused the anonymous reader (401 or 403), which says nothing about whether the tag exists.</summary>
    Denied,

    /// <summary>The registry did not answer within the deadline, or the connection failed.</summary>
    Unreachable,

    /// <summary>The name cannot be asked for, or the answer cannot be used, such as a success without a digest.</summary>
    Unusable
}
