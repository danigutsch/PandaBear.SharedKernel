namespace SharedKernel.Inventory.Tool;

/// <summary>What an <c>images</c> command does.</summary>
internal enum ImagesAction
{
    /// <summary>Judge every reference against the pin rule and the registry.</summary>
    PinsVerify,

    /// <summary>Write the digests that the registry serves for references that have none.</summary>
    PinsUpdate,

    /// <summary>Re-read the registry for every recorded published image.</summary>
    Published,

    /// <summary>Judge every stack against the standby parity contract.</summary>
    Parity
}
