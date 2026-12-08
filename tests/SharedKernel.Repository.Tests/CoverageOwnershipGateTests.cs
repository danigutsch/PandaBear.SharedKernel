namespace SharedKernel.Repository.Tests;

/// <summary>Guards that the coverage gate counts changed lines only from the test projects that own their source project.</summary>
public sealed class CoverageOwnershipGateTests
{
    [Fact]
    public async Task Without_ownership_configuration_every_report_counts_and_the_evidence_is_unchanged()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope(ownership: null);
        CoverageOwnershipScenarios.Write(scope, "Other.Tests", [1, 2, 3]);
        scope.WriteFile("results/flat.cobertura.xml", CoverageTestScope.Report("src/Core.cs", [(4, true, null), (5, false, null)]));

        // Act
        var result = await scope.RecordAndVerify("results");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("Coverage: 4/5 ", StringComparison.Ordinal);
        CoverageOwnershipScenarios.EvidenceProperties(scope).ShouldBe(
            ["passed", "thresholdPercent", "covered", "total", "revision", "parents", "base", "configurationSha256", "reports"]);
    }

    [Fact]
    public async Task A_test_project_named_for_its_test_type_owns_the_source_project()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        CoverageOwnershipScenarios.Write(scope, "Core.Tests.Unit", [1, 2, 3, 4]);

        // Act
        var result = await scope.RecordAndVerify("results");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("Coverage: 4/5 ", StringComparison.Ordinal);
        CoverageOwnershipScenarios.Incidental(scope).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_non_owning_test_project_cannot_cover_changed_lines()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        CoverageOwnershipScenarios.Write(scope, "Other.Tests", [1, 2, 3, 4, 5]);
        CoverageOwnershipScenarios.Write(scope, "Core.Tests", []);

        // Act
        var result = await scope.RecordAndVerify("results");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Output.ShouldContain("Coverage: 0/5 ", StringComparison.Ordinal);
        CoverageOwnershipScenarios.Incidental(scope).ShouldBe(["src/Core.cs:1,2,3,4,5"]);
    }

    [Fact]
    public async Task An_owning_test_project_covers_changed_lines_and_the_rest_is_reported_as_incidental()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        CoverageOwnershipScenarios.Write(scope, "Core.Tests", [1, 2, 3, 4]);
        CoverageOwnershipScenarios.Write(scope, "Other.Tests", [5]);

        // Act
        var result = await scope.RecordAndVerify("results");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("Coverage: 4/5 ", StringComparison.Ordinal);
        CoverageOwnershipScenarios.Incidental(scope).ShouldBe(["src/Core.cs:5"]);
    }

    [Fact]
    public async Task Several_owning_test_projects_union_their_hits()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope("""{ "owners": [{ "tests": "Extra.Tests", "covers": ["src/*"] }] }""");
        CoverageOwnershipScenarios.Write(scope, "Core.Tests", [1, 2]);
        CoverageOwnershipScenarios.Write(scope, "Extra.Tests", [3, 4, 5]);

        // Act
        var result = await scope.RecordAndVerify("results");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("Coverage: 5/5 ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_non_owner_owns_nothing_even_by_name()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope("""{ "nonOwners": ["Core.Tests"] }""");
        CoverageOwnershipScenarios.Write(scope, "Core.Tests", [1, 2, 3, 4, 5]);

        // Act
        var result = await scope.RecordAndVerify("results");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("no owning test project", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changed_file_that_no_owning_test_project_reports_fails()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        CoverageOwnershipScenarios.Write(scope, "Other.Tests", [1, 2, 3, 4, 5]);

        // Act
        var result = await scope.RecordAndVerify("results");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("src/Core.cs has no owning test project", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_report_outside_the_per_module_layout_fails_when_ownership_is_enabled()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        scope.WriteFile("coverage.xml", CoverageTestScope.Report("src/Core.cs", [(1, true, null)]));

        // Act
        var result = await scope.RecordAndVerify("coverage.xml");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("coverage.xml", StringComparison.Ordinal);
        result.Error.ShouldContain("<test project>/<target framework>", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_report_outside_the_repository_fails_when_ownership_is_enabled()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        using var outside = new RepositoryTestScope();
        outside.WriteFile("Core.Tests/net10.0_linux-x64/coverage.cobertura.xml", CoverageTestScope.Report("src/Core.cs", [(1, true, null)]));
        var report = Path.Combine(outside.Root, "Core.Tests", "net10.0_linux-x64", "coverage.cobertura.xml");

        // Act
        var result = await scope.RecordAndVerify(report);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(report + " is not in a <test project>/<target framework> directory", StringComparison.Ordinal);
    }
}
