namespace SharedKernel.Inventory.Tool;

/// <summary>One change that brings a declared person's account into step, or the refusal that the owner cannot be reconciled.</summary>
/// <param name="Kind">The change, named as reported to the operator.</param>
/// <param name="Person">The declared person the change belongs to.</param>
/// <param name="UserId">The existing account identifier, or null when the account does not exist yet.</param>
internal sealed record HomeAssistantAccountAction(string Kind, HomeAssistantPerson Person, string? UserId)
{
    /// <summary>The account and its credential are missing.</summary>
    internal const string Create = "create";
    /// <summary>The account lacks the administrator group.</summary>
    internal const string Promote = "promote";
    /// <summary>The declared password is forced back on an existing account.</summary>
    internal const string SetPassword = "set-password";
    /// <summary>A declared login belongs to the permanent owner, which this tool never modifies.</summary>
    internal const string RefuseOwner = "refuse-owner";
}
