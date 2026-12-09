namespace SharedKernel.Inventory.Tool;

/// <summary>One gap in the protection of an account, with the single next action.</summary>
/// <param name="Account">The account the gap belongs to.</param>
/// <param name="Id">The finding identifier.</param>
/// <param name="Action">What to do next.</param>
internal sealed record AuthentikPostureFinding(string Account, string Id, string Action)
{
    /// <summary>Lists the identifiers from the worst consequence to the mildest. The order is the design: an account with no second factor at all outranks a set of recovery codes that is spent, which outranks one that is nearly spent.</summary>
    internal static string[] Ranked { get; } = ["no_second_factor", "recovery_codes_exhausted", "recovery_codes_uncounted"];
}
