namespace SharedKernel.IO;

/// <summary>Result of comparing a regular archive member with a manifest entry.</summary>
public enum TarMemberVerdict
{
    /// <summary>The regular member exists and any required digest matches.</summary>
    Match,

    /// <summary>The archive lacks the expected member.</summary>
    Missing,

    /// <summary>The member's SHA-256 digest differs.</summary>
    Changed,

    /// <summary>The archive contains a regular member absent from the manifest.</summary>
    Unexpected,
}
