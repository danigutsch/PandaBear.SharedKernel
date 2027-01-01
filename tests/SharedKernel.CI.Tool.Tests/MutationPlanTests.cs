namespace SharedKernel.CI.Tool.Tests;

/// <summary>Covers <c>plan-mutation-tests</c> and <c>verify-mutation-score</c>.</summary>
[TestScope(TestScope.Component)]
public sealed class MutationPlanTests : IDisposable
{
    private const string DomainConfig = "tests/Core.Tests/stryker-domain.json";

    private readonly RepositoryTestScope scope = new();

    /// <inheritdoc />
    public void Dispose() => scope.Dispose();

    [Fact]
    public async Task A_config_without_a_shard_size_is_one_job()
    {
        // Arrange
        scope.ConfigureMutation(DomainConfig);

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["plan-mutation-tests"], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.Trim().ShouldBe(
            """[{"config":"tests/Core.Tests/stryker-domain.json","shard":"","name":"Core.Tests-stryker-domain","directory":"tests/Core.Tests"}]""");
    }

    [Fact]
    public async Task A_config_whose_project_exceeds_the_shard_size_is_one_job_for_each_shard()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig);

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["plan-mutation-tests", "--config", DomainConfig], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.Trim().ShouldBe(
            """[{"config":"tests/Core.Tests/stryker-domain.json","shard":"1/2","name":"Core.Tests-stryker-domain-1-of-2","directory":"tests/Core.Tests"},"""
            + """{"config":"tests/Core.Tests/stryker-domain.json","shard":"2/2","name":"Core.Tests-stryker-domain-2-of-2","directory":"tests/Core.Tests"}]""");
    }

    [Fact]
    public async Task A_config_that_names_no_referenced_project_fails_when_a_shard_size_is_set()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig);
        scope.WriteFile(DomainConfig, """{ "stryker-config": { "project": "Other.csproj" } }""");

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["plan-mutation-tests"], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, "tests/Core.Tests/stryker-domain.json: \"project\" must name one project that the test project beside it references, so that mutation.shardSourceLines can count its source lines.");
    }

    [Fact]
    public async Task The_score_leaves_out_static_and_exempt_mutants_and_merges_the_reports_of_the_shards()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig, """ "minimumScores": { "tests/Core.Tests/stryker-domain.json": 50 }, "exemptions": ".config/mutation-exemptions.json" """);
        scope.WriteFile(".config/mutation-exemptions.json", """{ "exemptions": [{ "file": "src/Dependent/A.cs", "mutator": "String mutation", "original": "\"s\"", "replacement": "\"\"", "reason": "The text is only shown." }] }""");
        MutationReportFile.Write(scope, "shard-1", MutationReportFile.Mutant(1, "Killed", "Equality mutation", 3, 22, 3, 27, "x >= 1"), MutationReportFile.Mutant(2, "Ignored", "String mutation", 4, 16, 4, 19, "\"\""), MutationReportFile.Mutant(3, "Ignored", "Equality mutation", 3, 22, 3, 27, "x < 1"), MutationReportFile.Mutant(4, "Ignored", "Boolean mutation", 3, 22, 3, 27, "true"));
        MutationReportFile.Write(scope, "shard-2", MutationReportFile.Mutant(1, "Ignored", "Equality mutation", 3, 22, 3, 27, "x >= 1"), MutationReportFile.Mutant(2, "Survived", "String mutation", 4, 16, 4, 19, "\"\""), MutationReportFile.Mutant(3, "Survived", "Equality mutation", 3, 22, 3, 27, "x < 1"), MutationReportFile.Mutant(4, "Killed", "Boolean mutation", 3, 22, 3, 27, "true", isStatic: true));

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["verify-mutation-score", "--reports", "reports"], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("| `tests/Core.Tests/stryker-domain.json` | 50.00% | 50.00% | 1 | 0 | 1 | 0 | 1 | 1 |", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_score_below_the_minimum_an_unfinished_shard_and_an_unused_exemption_fail()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig, """ "minimumScores": { "tests/Core.Tests/stryker-domain.json": 50.01 }, "exemptions": ".config/mutation-exemptions.json" """);
        scope.WriteFile(".config/mutation-exemptions.json", """{ "exemptions": [{ "file": "src/Dependent/A.cs", "mutator": "String mutation", "original": "\"t\"", "replacement": "\"\"", "reason": "Gone." }] }""");
        var none = await RepositoryToolInvocation.Run(scope.Root, ["verify-mutation-score", "--reports", "reports"], new ProcessLog().Run, TestContext.Current.CancellationToken);
        MutationReportFile.Write(scope, "shard-1", MutationReportFile.Mutant(1, "Killed", "Equality mutation", 3, 22, 3, 27, "x >= 1"), MutationReportFile.Mutant(3, "Ignored", "Equality mutation", 3, 22, 3, 27, "x < 1"));
        var unfinished = await RepositoryToolInvocation.Run(scope.Root, ["verify-mutation-score", "--reports", "reports"], new ProcessLog().Run, TestContext.Current.CancellationToken);
        MutationReportFile.Write(scope, "shard-2", MutationReportFile.Mutant(1, "Ignored", "Equality mutation", 3, 22, 3, 27, "x >= 1"), MutationReportFile.Mutant(3, "Survived", "Equality mutation", 3, 22, 3, 27, "x < 1"));

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["verify-mutation-score", "--reports", "reports"], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        none.ShouldFail(2, "The mutation scores do not meet the configuration.");
        none.Output.ShouldContain("tests/Core.Tests/stryker-domain.json: found no report.", StringComparison.Ordinal);
        unfinished.Output.ShouldContain("tests/Core.Tests/stryker-domain.json: 1 mutants are in no report of a shard. A shard did not finish.", StringComparison.Ordinal);
        result.ShouldFail(2, "The mutation scores do not meet the configuration.");
        result.Output.ShouldContain("tests/Core.Tests/stryker-domain.json: the score 50.00% is below the minimum 50.01%.", StringComparison.Ordinal);
        result.Output.ShouldContain("src/Dependent/A.cs: the exemption of String mutation `\"t\"` matches no surviving mutant. Remove it.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mutant_that_its_own_shard_ignores_is_not_a_sign_of_an_unfinished_shard()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig);
        MutationReportFile.Write(scope, "shard-1", MutationReportFile.Mutant(1, "Killed", "Equality mutation", 3, 22, 3, 27, "x >= 1"), MutationReportFile.Mutant(2, "Ignored", "String mutation", 4, 16, 4, 19, "\"\""), MutationReportFile.Mutant(3, "Ignored", "Equality mutation", 3, 22, 3, 27, "x < 1", reason: "Removed by block already covered filter"));
        MutationReportFile.Write(scope, "shard-2", MutationReportFile.Mutant(1, "Ignored", "Equality mutation", 3, 22, 3, 27, "x >= 1"), MutationReportFile.Mutant(2, "Ignored", "String mutation", 4, 16, 4, 19, "\"\"", reason: "Removed by block already covered filter"), MutationReportFile.Mutant(3, "Ignored", "Equality mutation", 3, 22, 3, 27, "x < 1"));

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["verify-mutation-score", "--reports", "reports"], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("| `tests/Core.Tests/stryker-domain.json` | 100.00% | n/a | 1 | 0 | 0 | 0 | 0 | 0 |", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_shards_leave_out_the_file_names_that_the_config_excludes()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig);
        scope.WriteFile(DomainConfig, """{ "stryker-config": { "project": "Dependent.csproj", "mutate": ["**/*.cs", "!**/A.cs"] } }""");

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["plan-mutation-tests"], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("\"shard\":\"\"", StringComparison.Ordinal, "B.cs and Sub/C.cs have 3 lines together, which is one shard.");
    }

    [Fact]
    public async Task A_config_with_mutate_patterns_that_shards_cannot_follow_is_one_job()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig);
        scope.WriteFile(DomainConfig, """{ "stryker-config": { "project": "Dependent.csproj", "mutate": ["**/A.cs", "**/B.cs"] } }""");

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["plan-mutation-tests"], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("\"shard\":\"\"", StringComparison.Ordinal);
    }
}
