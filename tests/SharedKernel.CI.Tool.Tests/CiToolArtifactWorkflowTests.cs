using SharedKernel.CI.Tool.Tests.Conventions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the selection job's tool artifact and SDK, and the sparse tool restore cache.</summary>
[TestScope(TestScope.Architecture)]
public sealed class CiToolArtifactWorkflowTests
{
    [Fact]
    public void Every_job_after_selection_uses_the_tool_artifact_from_selection()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var caller = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var selecting = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-selection-reusable.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Act
        var selection = WorkflowJobs.Read(selecting, "selection");

        // Assert
        selection.ShouldContain("ci_tool_artifact_id: ${{ steps.ci-tool-artifact.outputs.artifact-id }}", StringComparison.Ordinal);
        selection.ShouldContain("        id: ci-tool-artifact\n        if: steps.selection.outputs.build_required == 'true'\n", StringComparison.Ordinal);
        selection.ShouldContain("path: ${{ runner.temp }}/sharedkernel-ci-tool", StringComparison.Ordinal);
        WorkflowJobs.Read(caller, "validate").ShouldContain("      tool-artifact-id: ${{ needs.selection.outputs.ci_tool_artifact_id }}\n", StringComparison.Ordinal);
        foreach (var job in new[] { "tests", "build", "format", "coverage" })
        {
            var consumer = WorkflowJobs.Read(reusable, job);
            consumer.ShouldContain("uses: ./tool-source/.github/actions/download-selection-tool", StringComparison.Ordinal);
            consumer.ShouldContain("artifact-id: ${{ inputs.tool-artifact-id }}", StringComparison.Ordinal);
            consumer.ShouldNotContain("project: tools/SharedKernel.CI.Tool", StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Selection_installs_the_sdk_of_the_calling_repository_before_it_selects()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-selection-reusable.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Act
        var beforeSelection = WorkflowJobs.Read(workflow, "selection").Split("      - name: Select affected test projects\n")[0];

        // Assert
        beforeSelection.ShouldContain("        if: hashFiles('global.json') != ''\n        uses: actions/setup-dotnet@", StringComparison.Ordinal);
        beforeSelection.ShouldContain("          global-json-file: global.json\n", StringComparison.Ordinal);
    }

    [Fact]
    public void Selection_tool_download_checks_the_checkout_and_payload_before_use()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var path = Path.Combine(root, ".github", "actions", "download-selection-tool", "action.yml");

        // Act
        var action = File.ReadAllText(path);

        // Assert
        action.ShouldContain("artifact-ids: ${{ inputs.artifact-id }}", StringComparison.Ordinal);
        action.ShouldNotContain("github-token:", StringComparison.Ordinal);
        action.ShouldNotContain("run-id:", StringComparison.Ordinal);
        action.ShouldContain("git rev-parse HEAD", StringComparison.Ordinal);
        action.ShouldContain("sha256sum --check --strict checksums.sha256", StringComparison.Ordinal);
    }

    [Fact]
    public void The_sparse_source_build_caches_the_selected_tools_locked_restore()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Act
        var source = WorkflowJobs.Read(workflow, "source-build");

        // Assert
        source.ShouldContain("cache: true\n          cache-dependency-path: source-build/tools/${{ matrix.tool }}/packages.lock.json", StringComparison.Ordinal);
        source.ShouldContain("run: dotnet build \"tools/$TOOL\" -c Release", StringComparison.Ordinal);
        source.ShouldNotContain("download-selection-tool", StringComparison.Ordinal);
    }
}
