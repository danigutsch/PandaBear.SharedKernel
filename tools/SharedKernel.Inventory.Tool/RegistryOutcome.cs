namespace SharedKernel.Inventory.Tool;

/// <summary>What asking a registry for the digest of a tag came to.</summary>
internal enum RegistryOutcome
{
    /// <summary>The registry served a usable digest.</summary>
    Served,

    /// <summary>The registry answered with an HTTP status that is not success, such as a tag that no longer exists.</summary>
    Gone,

    /// <summary>The registry did not answer within the deadline, or the connection failed.</summary>
    Unreachable,

    /// <summary>The name cannot be asked for, or the answer cannot be used, such as a success without a digest.</summary>
    Unusable
}
