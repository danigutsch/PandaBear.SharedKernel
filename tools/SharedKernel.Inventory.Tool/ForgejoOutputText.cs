namespace SharedKernel.Inventory.Tool;

/// <summary>Makes text that the forge supplied safe to print.</summary>
internal static class ForgejoOutputText
{
    /// <summary>Replaces every control character, so that a name chosen by someone else cannot move the cursor or forge a line.</summary>
    internal static string Clean(string text) => string.Concat(text.Select(static c => char.IsControl(c) ? ' ' : c));
}
