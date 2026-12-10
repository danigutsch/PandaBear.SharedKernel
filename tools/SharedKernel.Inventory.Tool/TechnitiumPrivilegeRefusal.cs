namespace SharedKernel.Inventory.Tool;

/// <summary>A deliberate refusal to continue as an account that holds more privilege than the command needs; the message is the tool's own text.</summary>
/// <param name="message">The fixed reason that is printed to the operator.</param>
#pragma warning disable CA1032 // Only the message constructor is meaningful: the text is always built by this tool.
internal sealed class TechnitiumPrivilegeRefusal(string message) : Exception(message)
#pragma warning restore CA1032
{
    /// <summary>The exit code every command returns when it refuses an over-privileged account.</summary>
    internal const int ExitCode = 2;

    /// <summary>Builds the exact text printed when the account holds Administration rights.</summary>
    /// <param name="user">The account the command was told to sign in with.</param>
    /// <param name="rights">The granted rights, in the order View, Modify, Delete.</param>
    internal static string Text(string user, IReadOnlyList<string> rights)
        => $"Refused before any change: DNS account '{user}' holds Administration permission ({string.Join(", ", rights)}). "
            + "This command never needs it. Sign in with a dedicated account that has no Administration permission.";

    /// <summary>Builds the exact text printed when the server hides a declared zone, or the zone that encloses it, from the account.</summary>
    /// <param name="user">The account the command signed in with.</param>
    /// <param name="zone">The declared zone.</param>
    internal static string HiddenZone(string user, string zone)
        => $"Refused before any change: DNS account '{user}' may not view zone '{zone}' or the zone that encloses it, so the zone cannot be compared or created. "
            + "Grant the account View on that zone, or on the enclosing zone when the declared zone does not exist yet.";
}
