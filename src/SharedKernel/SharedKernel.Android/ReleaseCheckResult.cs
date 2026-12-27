namespace SharedKernel.Android;

/// <summary>What a release check found.</summary>
public sealed record ReleaseCheckResult
{
    /// <summary>Creates the result of a check.</summary>
    internal ReleaseCheckResult(int pinnedCount, int failureCount, int verifiedCount, int unprovenCount, int unsupportedCount, int unacknowledgedCount, bool usedNetwork)
    {
        PinnedCount = pinnedCount;
        FailureCount = failureCount;
        VerifiedCount = verifiedCount;
        UnprovenCount = unprovenCount;
        UnsupportedCount = unsupportedCount;
        UnacknowledgedCount = unacknowledgedCount;
        UsedNetwork = usedNetwork;
    }

    /// <summary>Gets the number of GitHub apps, each with a pin and a recorded release list.</summary>
    public int PinnedCount { get; }

    /// <summary>Gets the number of sources that failed, in the recorded lists or on the network.</summary>
    public int FailureCount { get; }

    /// <summary>Gets the number of sources whose published releases passed.</summary>
    public int VerifiedCount { get; }

    /// <summary>Gets the number of sources that could not be reached, for example because of a rate limit.</summary>
    public int UnprovenCount { get; }

    /// <summary>Gets the number of sources that are neither GitHub nor F-Droid, whose <c>overrideSource</c> selects another type, or whose filter needs backtracking or is not one that the check applies.</summary>
    public int UnsupportedCount { get; }

    /// <summary>Gets the number of unsupported sources that the policy does not name in <c>acknowledgedUnsupported</c>. Nothing is known about them.</summary>
    public int UnacknowledgedCount { get; }

    /// <summary>
    /// Gets the number of F-Droid apps when no published release was requested. An F-Droid app has no recorded list, so only the network can judge it.
    /// </summary>
    public int NotJudgedCount { get; internal init; }

    /// <summary>Gets a value indicating whether published releases were requested.</summary>
    public bool UsedNetwork { get; }

    /// <summary>
    /// Gets a value indicating whether at least one source passed: on the network when it was used, else in the recorded lists. Other sources can still be
    /// unproven; check <see cref="UnprovenCount"/> and <see cref="UnacknowledgedCount"/> too.
    /// </summary>
    public bool ProvedAnything => UsedNetwork ? VerifiedCount > 0 : PinnedCount > 0 && FailureCount == 0;
}
