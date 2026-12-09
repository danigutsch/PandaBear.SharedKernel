namespace SharedKernel.Inventory.Tool;

/// <summary>The text of the two placement modes.</summary>
internal static class PlacementModes
{
    /// <summary>The names of both modes, in the order that the gates are evaluated for a row.</summary>
    internal static readonly string[] Names = ["constrained", "unconstrained"];

    /// <summary>Gets the text of a mode.</summary>
    /// <param name="mode">The mode.</param>
    internal static string Name(PlacementMode mode) => mode == PlacementMode.Constrained ? "constrained" : "unconstrained";

    /// <summary>Reads the text of a mode.</summary>
    /// <param name="text">The text, or <see langword="null"/> when none was given.</param>
    /// <returns>The mode, or <see langword="null"/> when the text is none of the two names.</returns>
    internal static PlacementMode? Parse(string? text) => text switch
    {
        "constrained" => PlacementMode.Constrained,
        "unconstrained" => PlacementMode.Unconstrained,
        _ => null,
    };
}
