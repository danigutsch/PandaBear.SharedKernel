namespace SharedKernel.ContentRights;

/// <summary>The review state of a content credit.</summary>
public enum ContentCreditStatus
{
    /// <summary>The credit fields are recorded and wait for approval; nothing is public.</summary>
    Recorded = 0,

    /// <summary>An administrator approved the recorded fields; nothing is public until publication.</summary>
    Approved = 1,

    /// <summary>The approved fields appear with the content item in public output.</summary>
    Published = 2,

    /// <summary>The credit was withdrawn and no longer appears in public output.</summary>
    Withdrawn = 3,
}
