using System.Text.Json;

namespace SharedKernel.Repository.Tests;

/// <summary>Verifies the opt-in repository coverage denominator and its ownership and Release symbol evidence.</summary>
public sealed class WholeRepositoryCoverageTests
{
    [Fact]
    public async Task Counts_unchanged_sources_and_conditions_and_reports_hits_only_from_their_owners()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        scope.TrackedFiles = ["src/Core.cs", "src/Existing file.cs", "src/Ignore.g.cs", "README.md"];
        scope.WriteFile("src/Existing file.cs", "existing\n");
        CoverageOwnershipScenarios.Write(scope, "Core.Tests", [1, 2, 3, 4, 5]);
        scope.WriteFile("results/Core.Tests/net10.0_linux-x64/existing.cobertura.xml", CoverageTestScope.Report("src/Existing file.cs", [(1, false, "0% (0/2)")]));
        scope.WriteFile("results/Other.Tests/net10.0_linux-x64/other.cobertura.xml", CoverageTestScope.Report("src/Existing file.cs", [(1, true, "100% (2/2)")]));

        // Act
        var result = await scope.RecordAndVerifyRepository();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("5/8", StringComparison.Ordinal);
        using var receipt = JsonDocument.Parse(scope.ReadFile("TestResults/coverage-gate.json"));
        receipt.RootElement.GetProperty("scope").GetString().ShouldBe("wholeRepository");
        receipt.RootElement.GetProperty("base").ValueKind.ShouldBe(JsonValueKind.Null);
        receipt.RootElement.GetProperty("hitLines").GetInt64().ShouldBe(5L);
        receipt.RootElement.GetProperty("lines").GetInt64().ShouldBe(6L);
        receipt.RootElement.GetProperty("hitConditions").GetInt64().ShouldBe(0L);
        receipt.RootElement.GetProperty("conditions").GetInt64().ShouldBe(2L);
        CoverageOwnershipScenarios.Incidental(scope).ShouldBe(["src/Existing file.cs:1"]);
        using var details = JsonDocument.Parse(scope.ReadFile("TestResults/full-details.json"));
        details.RootElement.GetProperty("files").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Extra_executable_lines_or_conditions_in_another_target_count_as_uncovered_until_an_owner_exercises_them()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        scope.WriteFile("src/Core.cs", "one\ntwo\nthree\nfour\nfive\nsix\n");
        CoverageOwnershipScenarios.Write(scope, "Core.Tests", [1, 2, 3, 4, 5]);
        scope.WriteFile("results/Other.Tests/net10.0_linux-x64/coverage.cobertura.xml",
            CoverageTestScope.Report("src/Core.cs", [(3, true, "100% (2/2)"), (6, true, null)]));

        // Act
        var result = await scope.RecordAndVerifyRepository();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("5/8", StringComparison.Ordinal);
        CoverageOwnershipScenarios.Incidental(scope).ShouldBe(["src/Core.cs:6"]);
    }

    [Theory]
    [InlineData(true, "executable-symbols", 2)]
    [InlineData(false, "executable-symbols", 2)]
    [InlineData(true, "interface-symbols", 0)]
    [InlineData(false, "interface-symbols", 0)]
    public async Task An_empty_class_needs_symbol_evidence_for_its_absent_executable_lines(bool ownership, string symbols, int expected)
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope(ownership ? "{}" : null);
        scope.WriteSymbols(symbols);
        scope.WriteFile("results/Core.Tests/net10.0_linux-x64/coverage.cobertura.xml", CoverageTestScope.Report("src/Core.cs", []));

        // Act
        var result = await scope.RecordAndVerifyRepository();

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        if (expected == 0)
        {
            result.Output.ShouldContain("0/0", StringComparison.Ordinal);
        }
        else
        {
            result.Error.ShouldContain("symbols do not show it without executable code", StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task An_interface_only_symbol_cannot_excuse_executable_code_reported_by_another_target(bool emptyOwner, bool hit)
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        scope.WriteSymbols("interface-symbols");
        if (emptyOwner)
        {
            scope.WriteFile("results/Core.Tests/net10.0_linux-x64/coverage.cobertura.xml", CoverageTestScope.Report("src/Core.cs", []));
        }

        scope.WriteFile("results/Other.Tests/net11.0_linux-x64/coverage.cobertura.xml", CoverageTestScope.Report("src/Core.cs", [(1, hit, null)]));

        // Act
        var result = await scope.RecordAndVerifyRepository();

        // Assert
        result.ExitCode.ShouldBe(2, result.Output);
        result.Error.ShouldContain("src/Core.cs has no owning test project", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    public async Task A_nonowner_report_can_count_only_in_a_repository_without_ownership(bool ownership, int exitCode)
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope(ownership ? "{}" : null);
        CoverageOwnershipScenarios.Write(scope, "Other.Tests", [1, 2, 3, 4, 5]);

        // Act
        var result = await scope.RecordAndVerifyRepository();

        // Assert
        result.ExitCode.ShouldBe(exitCode, result.Error);
        if (ownership)
        {
            result.Error.ShouldContain("src/Core.cs has no owning test project", StringComparison.Ordinal);
            CoverageOwnershipScenarios.Incidental(scope).ShouldBe(["src/Core.cs:1,2,3,4,5"]);
        }
        else
        {
            result.Output.ShouldContain("5/5", StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_corrupted_portable_pdb_cannot_excuse_an_unreported_source()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        scope.WriteFile("src/Placeholder/bin/Release/net10.0/Placeholder.pdb", "BSJBmalformed");
        scope.WriteFile("results/Core.Tests/net10.0_linux-x64/coverage.cobertura.xml", "<coverage><packages /></coverage>");

        // Act
        var result = await scope.RecordAndVerifyRepository();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("is not a valid portable PDB", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("interface-symbols", 0)]
    [InlineData("constant-symbols", 0)]
    [InlineData("stale-symbols", 2)]
    [InlineData("executable-symbols", 2)]
    public async Task Permits_an_unreported_source_only_when_its_verified_symbols_prove_it_nonexecutable(string scenario, int exitCode)
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        scope.WriteSymbols(scenario);
        scope.WriteFile("results/Core.Tests/net10.0_linux-x64/coverage.cobertura.xml", "<coverage><packages /></coverage>");

        // Act
        var result = await scope.RecordAndVerifyRepository();

        // Assert
        result.ExitCode.ShouldBe(exitCode, result.Error);
        using var receipt = JsonDocument.Parse(scope.ReadFile("TestResults/coverage-gate.json"));
        receipt.RootElement.GetProperty("passed").GetBoolean().ShouldBe(exitCode == 0);
        receipt.RootElement.GetProperty("total").GetInt64().ShouldBe(0L);
    }

    [Fact]
    public async Task A_fully_exercised_owner_passes_for_the_entire_committed_tree()
    {
        // Arrange
        using var scope = CoverageOwnershipScenarios.Scope();
        CoverageOwnershipScenarios.Write(scope, "Core.Tests", [1, 2, 3, 4, 5]);
        scope.Patch = null;

        // Act
        var result = await scope.RecordAndVerifyRepository();

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("5/5", StringComparison.Ordinal);
    }
}
