namespace SharedKernel.Packages;

/// <summary>One entry of the <c>snapConnections</c> list.</summary>
/// <param name="Snap">The snap that has the plug.</param>
/// <param name="Plug">The plug.</param>
/// <param name="Slot">Optional. The slot as <c>snap:slot</c>, or <c>:slot</c> for a slot of the system; snapd selects it by default.</param>
internal sealed record SnapConnection(string Snap, string Plug, string? Slot = null)
{
    /// <summary>Gets the plug as snapd writes it.</summary>
    internal string PlugReference => $"{Snap}:{Plug}";
}
