using System.Text.Json;
using SharedKernel.CI.Tool.Tests.Conventions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the mutation shards of <c>.config/sharedkernel-ci.json</c> and the scheduled workflow that runs them.</summary>
public static class MutationShardCoverageTests
{
    [Fact]
    public static void The_shards_of_each_sharded_config_mutate_every_source_file_of_its_project_exactly_once()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        using var configuration = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".config", "sharedkernel-ci.json")));
        var shards = configuration.RootElement.GetProperty("mutation").GetProperty("shards").EnumerateArray().ToList();

        // Act
        var problems = new List<string>();
        foreach (var group in shards.GroupBy(static shard => shard.GetProperty("configFile").GetString()!, StringComparer.Ordinal))
        {
            using var strykerConfig = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, group.Key)));
            var projectFile = strykerConfig.RootElement.GetProperty("stryker-config").GetProperty("project").GetString()!;
            var projectDirectory = Path.GetDirectoryName(Directory.EnumerateFiles(Path.Combine(root, "src"), projectFile, SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(Path.Combine(root, "tools"), projectFile, SearchOption.AllDirectories)).ToList().ShouldHaveSingleItem())!;
            var sources = Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(projectDirectory, file).Replace('\\', '/'))
                .Where(static path => !path.StartsWith("obj/", StringComparison.Ordinal) && !path.StartsWith("bin/", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .ToList();
            sources.ShouldNotBeEmpty();
            foreach (var source in sources)
            {
                var matching = group
                    .Where(shard => shard.GetProperty("mutate").EnumerateArray().Any(pattern => StrykerGlob.IsMatch(pattern.GetString()!, source)))
                    .Select(static shard => shard.GetProperty("name").GetString()!)
                    .ToList();
                if (matching.Count != 1)
                {
                    problems.Add(source + " is mutated by " + matching.Count + " shards: " + string.Join(", ", matching));
                }
            }
        }

        // Assert
        problems.ShouldBeEmpty();
    }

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

    [Theory]
    [InlineData("**/A[a-t]*.cs", "Account.cs", true)]
    [InlineData("**/A[a-t]*.cs", "Au.cs", false)]
    [InlineData("**/A[a-t]*.cs", "sub/Ab.cs", true)]
    [InlineData("**/B*.cs", "AB.cs", false)]
    [InlineData("**/[Q-R]*.cs", "Radicale.cs", true)]
    [InlineData("**/[Q-R]*.cs", "Sub/Quota.cs", true)]
    [InlineData("**/[J-K]*.cs", "Lan.cs", false)]
    [InlineData("**/?b.cs", "Ab.cs", true)]
    [InlineData("**/?b.cs", "Abc.cs", false)]
    [InlineData("Program.cs", "Program.cs", true)]
    [InlineData("Program.cs", "ProgramXcs", false)]
    public static void The_shard_glob_helper_matches_names_by_class_range_and_wildcard(string pattern, string path, bool expected)
    {
        // Act, Assert
        StrykerGlob.IsMatch(pattern, path).ShouldBe(expected);
    }

    [Theory]
    [InlineData("!**/A.cs")]
    [InlineData("**/{A,B}.cs")]
    public static void The_shard_glob_helper_refuses_syntax_it_does_not_model(string pattern)
    {
        // Act, Assert
        new Func<object?>(() => StrykerGlob.IsMatch(pattern, "A.cs")).ShouldThrow<NotSupportedException>();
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
}
