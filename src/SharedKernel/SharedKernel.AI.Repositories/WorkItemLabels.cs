using SharedKernel.Forge;

namespace SharedKernel.AI.Repositories;

/// <summary>The labels that show where an issue stands when coding agents work on issues.</summary>
public static class WorkItemLabels
{
    /// <summary>A person says that an agent may start.</summary>
    public const string Ready = "agent: ready";

    /// <summary>The issue does not meet the standard that <see cref="WorkItemReader"/> checks.</summary>
    public const string NeedsInformation = "agent: needs info";

    /// <summary>An agent is working on it.</summary>
    public const string Working = "agent: working";

    /// <summary>An agent stopped, and a person has to look.</summary>
    public const string Blocked = "agent: blocked";

    /// <summary>A pull request of an agent waits for review.</summary>
    public const string InReview = "agent: in review";

    /// <summary>Gets every label, for <c>RepositoryLabelSync</c>.</summary>
    public static IReadOnlyList<RepositoryLabel> All { get; } =
    [
        new(Ready, "0e8a16", "Complete, and an agent may start on it"),
        new(NeedsInformation, "fbca04", "Not complete enough for an agent"),
        new(Working, "1d76db", "An agent is working on it"),
        new(Blocked, "b60205", "An agent stopped and a person has to look"),
        new(InReview, "5319e7", "A pull request of an agent waits for review"),
    ];
}
