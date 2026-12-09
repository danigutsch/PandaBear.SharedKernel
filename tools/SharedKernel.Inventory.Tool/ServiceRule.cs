namespace SharedKernel.Inventory.Tool;

/// <summary>What a service type requires an entry to state about why it is not behind the ingress, or which name serves it.</summary>
internal enum ServiceRule
{
    /// <summary>Nothing more than the type itself.</summary>
    None,

    /// <summary>A reason why the surface is reached directly and not through the ingress.</summary>
    Reason,

    /// <summary>The name that publishes the surface, or a reason why it is served at no name.</summary>
    PublishedOrReason
}
