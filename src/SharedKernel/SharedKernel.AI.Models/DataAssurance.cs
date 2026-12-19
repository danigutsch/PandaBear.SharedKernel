namespace SharedKernel.AI.Models;

/// <summary>What a <see cref="DataProtection"/> rests on.</summary>
public enum DataAssurance
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The person who set up the provider said so.</summary>
    Declared,

    /// <summary>The provider states it in its policy.</summary>
    StatedByProvider,

    /// <summary>Every request demands it, and the provider refuses a request that it cannot serve that way.</summary>
    SentWithRequest,

    /// <summary>The model runs on this machine.</summary>
    StaysLocal,
}
