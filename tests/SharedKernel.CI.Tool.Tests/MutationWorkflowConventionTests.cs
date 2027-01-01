using System.Text.Json;
using SharedKernel.CI.Tool.Tests.Conventions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the mutation configs of <c>.config/sharedkernel-ci.json</c> and the workflows that run them.</summary>
[TestScope(TestScope.Architecture)]
public static class MutationWorkflowConventionTests
{
    [Fact]
    public static void A_mutation_config_filters_out_the_explicit_tests_of_its_test_project()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        using var configuration = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".config", "sharedkernel-ci.json")));
        var configFiles = configuration.RootElement.GetProperty("mutation").GetProperty("configFiles").EnumerateArray()
            .Select(static file => file.GetString()!).ToList();

        // Act: Stryker leaves a mutant that every test must assess untested while its MTP runner discovers a test that never runs.
        var unfiltered = configFiles.Where(file =>
        {
            var directory = Path.GetDirectoryName(Path.Combine(root, file))!;
            var hasExplicitTest = Directory.EnumerateFiles(directory, "*.cs", SearchOption.TopDirectoryOnly)
                .Any(static source => File.ReadLines(source).Any(static line => line.TrimStart() is ['[', ..] && !line.Contains('"', StringComparison.Ordinal) && line.Contains("Explicit = true", StringComparison.Ordinal)));
            using var strykerConfig = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, file)));
            return hasExplicitTest && !strykerConfig.RootElement.GetProperty("stryker-config").TryGetProperty("test-case-filter", out _);
        }).ToList();

        // Assert
        configFiles.ShouldNotBeEmpty();
        unfiltered.ShouldBeEmpty();
    }

    [Fact]
    public static void The_mutation_workflow_runs_only_on_a_schedule_or_on_demand_and_never_in_a_fork()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "mutation.yml"));

        // Act
        var triggers = workflow[..workflow.IndexOf("\npermissions:\n", StringComparison.Ordinal)];

        // Assert
        triggers.ShouldContain("  schedule:\n", StringComparison.Ordinal);
        triggers.ShouldContain("  workflow_dispatch:\n", StringComparison.Ordinal);
        triggers.ShouldNotContain("pull_request", StringComparison.Ordinal);
        triggers.ShouldNotContain("push:", StringComparison.Ordinal);
        workflow.ShouldContain("github.repository == 'danigutsch/PandaBear.SharedKernel'", StringComparison.Ordinal);
        workflow.ShouldContain("permissions:\n  contents: read\n", StringComparison.Ordinal);
    }

    [Fact]
    public static void The_reusable_mutation_workflow_stages_a_pinned_candidate_only_on_request_and_then_runs_its_tool()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();

        // Act
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "mutation-reusable.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Assert
        workflow.ShouldContain("      stage-candidate:\n", StringComparison.Ordinal);
        workflow.ShouldContain(
            "        if: inputs.stage-candidate\n        uses: ./tool-source/.github/actions/stage-candidate\n",
            StringComparison.Ordinal,
            "A repository that restores SharedKernel packages from a pinned candidate needs its feed before Stryker builds.");
        workflow.ShouldContain("            scripts\n", StringComparison.Ordinal, "The staging action runs scripts/stage-candidate.sh of the tool source.");
        workflow.ShouldContain(
            "project: ${{ inputs.stage-candidate && '' || 'tools/SharedKernel.CI.Tool' }}",
            StringComparison.Ordinal,
            "Staging builds the tool of the pinned revision, so the tool source is not built a second time.");
        workflow.ShouldContain("tool=\"${SHAREDKERNEL_SOURCE:-tool-source}/tools/SharedKernel.CI.Tool\"\n", StringComparison.Ordinal);
    }

    [Fact]
    public static void The_reusable_mutation_workflow_lets_each_job_of_a_matrix_name_its_own_artifact()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();

        // Act
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "mutation-reusable.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Assert
        workflow.ShouldContain("      artifact-name:\n", StringComparison.Ordinal);
        workflow.ShouldContain("        default: mutation-reports\n", StringComparison.Ordinal, "A caller with one job keeps the artifact name it downloads today.");
        workflow.ShouldContain(
            "          name: ${{ inputs.artifact-name }}\n",
            StringComparison.Ordinal,
            "Two jobs of one run cannot upload an artifact of the same name, so a caller that runs shards as a matrix names each.");
    }
}
