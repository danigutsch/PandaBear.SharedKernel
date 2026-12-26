namespace SharedKernel.Android;

/// <summary>What a release check found.</summary>
/// <param name="PinnedCount">The number of GitHub apps, each with a pin and a recorded release list.</param>
/// <param name="FailureCount">The number of sources that failed, in the recorded lists or on the network.</param>
/// <param name="VerifiedCount">The number of sources whose published releases passed.</param>
/// <param name="UnprovenCount">The number of sources that could not be reached, for example because of a rate limit.</param>
/// <param name="UnsupportedCount">The number of sources that are neither GitHub nor F-Droid.</param>
/// <param name="UsedNetwork">Whether published releases were requested.</param>
public sealed record ReleaseCheckResult(int PinnedCount, int FailureCount, int VerifiedCount, int UnprovenCount, int UnsupportedCount, bool UsedNetwork)
{
    /// <summary>Gets a value indicating whether at least one source passed: on the network when it was used, else in the recorded lists.</summary>
    public bool ProvedAnything => UsedNetwork ? VerifiedCount > 0 : PinnedCount > 0 && FailureCount == 0;
}
