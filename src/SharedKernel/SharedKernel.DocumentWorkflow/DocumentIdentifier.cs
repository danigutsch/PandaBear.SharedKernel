namespace SharedKernel.DocumentWorkflow;

/// <summary>Checks the bounded opaque identifiers recorded in lifecycle and audit state.</summary>
internal static class DocumentIdentifier
{
    /// <summary>The maximum length of an actor pseudonym, correlation identifier, lane, or reason code.</summary>
    internal const int MaximumLength = 128;

    /// <summary>Returns whether the value is nonblank and within the identifier limit.</summary>
    internal static bool IsBounded(string? value) => IsBounded(value, MaximumLength);

    /// <summary>Returns whether the value is nonblank and within the given limit.</summary>
    internal static bool IsBounded(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;
}
