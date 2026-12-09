namespace SharedKernel.Inventory.Tool;

/// <summary>Reads a credential from the environment variable that a declaration names, and refuses a placeholder.</summary>
internal static class SmokeSecret
{
    private static readonly string[] Placeholders = ["", "CHANGE_ME", "REDACTED", "TODO"];

    /// <summary>Returns the credential, or <see langword="null"/> when the variable is unset, blank or still a placeholder.</summary>
    /// <param name="read">Reads one environment variable.</param>
    /// <param name="reference">The variable name from the declaration.</param>
    internal static string? Read(Func<string, string?> read, string reference)
        => read(reference) is { } value && !Placeholders.Contains(value.Trim().ToUpperInvariant(), StringComparer.Ordinal) ? value : null;
}
