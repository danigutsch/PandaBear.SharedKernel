namespace SharedKernel.DocumentWorkflow;

/// <summary>Names the lifecycle operation recorded in an audit entry.</summary>
public enum DocumentLifecycleOperation
{
    /// <summary>No operation was recorded.</summary>
    None = 0,
    /// <summary>The first revision of a lineage was generated.</summary>
    Generate = 1,
    /// <summary>A revision was generated to replace an earlier one.</summary>
    Regenerate = 2,
    /// <summary>Human review started.</summary>
    BeginReview = 3,
    /// <summary>A staff override changed an editable field.</summary>
    EditField = 4,
    /// <summary>A reviewer approved a lane.</summary>
    Approve = 5,
    /// <summary>A reviewer returned the revision for changes.</summary>
    RequestChanges = 6,
    /// <summary>The approved revision was sealed with its artifact.</summary>
    Finalize = 7,
    /// <summary>A newer finalized revision replaced this finalized revision.</summary>
    Supersede = 8,
    /// <summary>A finalized revision was withdrawn from use.</summary>
    Void = 9,
    /// <summary>The lineage was marked as requiring regeneration.</summary>
    RequireRegeneration = 10,
    /// <summary>An expired unfinalized revision was purged.</summary>
    PurgeDraft = 11,

    /// <summary>An unfinalized revision was discarded at the host's request, such as an erasure.</summary>
    DiscardDraft = 12,
}
