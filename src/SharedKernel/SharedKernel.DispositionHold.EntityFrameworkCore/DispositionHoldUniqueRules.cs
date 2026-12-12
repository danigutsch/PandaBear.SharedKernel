namespace SharedKernel.DispositionHold.EntityFrameworkCore;

/// <summary>The unique rules of the hold table, as a save that translates unique violations reports them.</summary>
public static class DispositionHoldUniqueRules
{
    /// <summary>The rule of the hold key: a hold with the same caller-sent identifier is already stored.</summary>
    public const string HoldId = "disposition-hold.id";
}
