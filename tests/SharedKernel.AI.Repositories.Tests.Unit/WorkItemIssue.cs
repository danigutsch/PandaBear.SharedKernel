namespace SharedKernel.AI.Repositories.Tests.Unit;

/// <summary>Builds the issues that the work item tests read.</summary>
internal static class WorkItemIssue
{
    /// <summary>An open issue with the ready label.</summary>
    public static RepositoryIssue Create(string body) =>
        new(4, "Render a table as CSV", body, "developer", [WorkItemLabels.Ready], true, new Uri("https://forge.example/owner/name"));
}
