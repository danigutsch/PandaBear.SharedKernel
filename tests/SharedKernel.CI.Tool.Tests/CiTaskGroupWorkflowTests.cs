using SharedKernel.CI.Tool.Tests.Conventions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Checks the hosted selection and required aggregate across CI event groups.</summary>
[TestScope(TestScope.Architecture)]
public static class CiTaskGroupWorkflowTests
{
    [Fact]
    public static void Pull_requests_and_pushes_pass_the_base_revision_of_their_event_to_source_selection()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var selecting = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-selection-reusable.yml"));

        // Act
        var selection = WorkflowJobs.Read(selecting, "selection");

        // Assert
        selection.ShouldContain(
            "          EVENT_NAME: ${{ github.event_name }}\n"
                + "          PUSH_BEFORE: ${{ github.event.before }}\n"
                + "          MERGE_GROUP_BASE: ${{ github.event.merge_group.base_sha }}\n",
            StringComparison.Ordinal);
        selection.ShouldContain(
            " resolve-base --event \"$EVENT_NAME\" --push-before \"$PUSH_BEFORE\" --merge-group-base \"$MERGE_GROUP_BASE\" --github-output \"$GITHUB_OUTPUT\"\n"
                + "          BASE_SHA=\"$(sed -n 's/^base_sha=//p' \"$GITHUB_OUTPUT\" | tail -n 1)\"\n",
            StringComparison.Ordinal,
            "Scheduled and ordinary manual runs resolve no base and select the whole solution.");
        workflow.ShouldContain("  push:\n    branches: [main]\n", StringComparison.Ordinal);
        workflow.ShouldContain("  schedule:\n", StringComparison.Ordinal);
        WorkflowJobs.Read(workflow, "selection").ShouldContain("inputs.candidate_version == '' && inputs.baseline_candidate_version == ''", StringComparison.Ordinal);
    }

    [Fact]
    public static void The_workflow_lint_compares_a_pull_request_with_the_first_parent_of_the_tested_merge()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();

        // Act
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "actionlint-reusable.yml"));

        // Assert
        workflow.ShouldContain("BASE_SHA=\"$(git rev-parse HEAD^1)\"\n", StringComparison.Ordinal);
        workflow.ShouldNotContain(
            "pull_request.base.sha",
            StringComparison.Ordinal,
            "The base commit of the event can be older than the merge, so the comparison would include changes that are already on main.");
    }

    [Fact]
    public static void The_required_aggregate_still_runs_when_a_dependency_fails_or_is_skipped()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var triggers = workflow[..workflow.IndexOf("\npermissions:\n", StringComparison.Ordinal)];
        var aggregate = WorkflowJobs.Read(workflow, "validation-summary");

        // Assert
        triggers.ShouldNotContain("paths:", StringComparison.Ordinal);
        triggers.ShouldNotContain("paths-ignore:", StringComparison.Ordinal);
        aggregate.ShouldContain("    name: SharedKernel Validation\n", StringComparison.Ordinal);
        aggregate.ShouldContain("always()", StringComparison.Ordinal);
        aggregate.ShouldContain("test \"$SELECTION_RESULT\" = success", StringComparison.Ordinal);
        aggregate.ShouldContain("test \"$QUALITY_RESULT\" = success", StringComparison.Ordinal);
    }
}
