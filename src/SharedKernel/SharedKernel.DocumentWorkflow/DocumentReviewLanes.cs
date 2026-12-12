using System.Collections.Immutable;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Provides review lane configurations.</summary>
public static class DocumentReviewLanes
{
    /// <summary>The lane of a single reviewer.</summary>
    public const string Approval = "approval";

    /// <summary>Gets the configuration in which one authorized reviewer approves each revision.</summary>
    public static ImmutableArray<string> SingleReviewer { get; } = [Approval];
}
