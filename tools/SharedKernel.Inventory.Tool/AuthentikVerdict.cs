namespace SharedKernel.Inventory.Tool;

/// <summary>How one live Authentik object relates to what the declaration expects.</summary>
internal enum AuthentikVerdict
{
    /// <summary>The declaration names the object.</summary>
    Declared,

    /// <summary>Authentik's own system blueprints own the object.</summary>
    Managed,

    /// <summary>The declaration records the object as deliberately live-only, with a reason.</summary>
    LiveOnly,

    /// <summary>Nothing accounts for the object, which is drift.</summary>
    Unaccounted
}
