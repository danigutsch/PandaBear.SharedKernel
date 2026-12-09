namespace SharedKernel.Inventory.Tool;

/// <summary>Which names in a stack's environment hold a published bind, as a site spells them.</summary>
/// <param name="Suffix">The text that a bind name ends with.</param>
/// <param name="Numbered">Whether digits may follow the suffix, for a stack that publishes several binds.</param>
internal sealed record BindKeys(string Suffix, bool Numbered)
{
    /// <summary>Returns whether the name holds a bind.</summary>
    internal bool Matches(string name) => (Numbered ? name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') : name).EndsWith(Suffix, StringComparison.Ordinal);
}
