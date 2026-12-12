using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests SKTEST025, which reports a test or data row that is skipped without a condition.</summary>
public sealed class UnconditionalSkipAnalyzerTests
{
    private const string DiagnosticId = TestingDiagnosticIds.UnconditionalSkip;

    [Theory]
    [InlineData("""[Fact(Skip = "Flaky on CI")]""", "Fact(Skip = \"Flaky on CI\")", "[Fact(Skip = ...)]")]
    [InlineData("""[Theory(Skip = Reasons.Broken)] [InlineData(1)]""", "Theory(Skip = Reasons.Broken)", "[Theory(Skip = ...)]")]
    [InlineData("""[Fact(Skip = "", SkipType = typeof(Conditions))]""", "Fact(Skip = \"\", SkipType = typeof(Conditions))", "[Fact(Skip = ...)]")]
    [InlineData("""[DatabaseFact(Skip = "Needs a server")]""", "DatabaseFact(Skip = \"Needs a server\")", "[DatabaseFact(Skip = ...)]")]
    [InlineData("""[Theory] [InlineData(1, Skip = "Broken row")]""", "InlineData(1, Skip = \"Broken row\")", "[InlineData(Skip = ...)]")]
    public async Task A_skip_without_a_condition_is_reported(string attributes, string reported, string subject)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.SkipSource(attributes, "public void Runs(int value = 0) { }"));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        SkipAndDelayScenario.Text(diagnostic).ShouldBe(reported);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldStartWith(subject + " skips the test unconditionally", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""[Fact]""")]
    [InlineData("""[Fact(Skip = "Needs Docker", SkipUnless = nameof(Conditions.HasDocker), SkipType = typeof(Conditions))]""")]
    [InlineData("""[Fact(Skip = "Not on Windows", SkipWhen = nameof(Conditions.IsWindows), SkipType = typeof(Conditions))]""")]
    [InlineData("""[Fact(Skip = null)]""")]
    [InlineData("""[DatabaseFact]""")]
    [InlineData("""[Theory] [InlineData(1, Skip = "Needs Docker", SkipUnless = nameof(Conditions.HasDocker), SkipType = typeof(Conditions))]""")]
    [InlineData("""[Fact(Explicit = true)]""")]
    [InlineData("""[DockerFact]""")]
    [InlineData("""[DockerFact(Skip = "Docker is not running")]""")]
    [InlineData("""[SkipLibrary.LibraryDockerFact]""")]
    [InlineData("""[SkipLibrary.LibraryDockerFact(Skip = "Docker is not running")]""")]
    public async Task A_conditional_skip_or_a_running_test_is_not_reported(string attributes)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.SkipSource(attributes, "public void Runs(int value = 0) { }"));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""public void Runs() { Assert.Skip("Not ready"); }""", "Assert.Skip")]
    [InlineData("""public void Runs() { var ready = false; Assert.Skip("Not ready"); }""", "Assert.Skip")]
    [InlineData("""public void Runs() => Assert.Skip("Not ready");""", "Assert.Skip")]
    [InlineData("""public void Runs() { Assert.SkipWhen(true, "Always"); }""", "Assert.SkipWhen")]
    [InlineData("""public void Runs() { if (Conditions.HasDocker) { Assert.SkipUnless(false, "Never"); } }""", "Assert.SkipUnless")]
    public async Task An_assertion_that_always_skips_is_reported(string method, string subject)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.SkipSource("[Fact]", method));

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(CultureInfo.InvariantCulture).ShouldStartWith(subject + " skips the test unconditionally", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""public void Runs() { if (!Conditions.HasDocker) { Assert.Skip("Needs Docker"); } }""")]
    [InlineData("""public void Runs() { if (!Conditions.HasDocker) { return; } Assert.Skip("Unreachable when Docker is missing"); }""")]
    [InlineData("""public void Runs() { Assert.SkipUnless(Conditions.HasDocker, "Needs Docker"); }""")]
    [InlineData("""public void Runs() { Assert.SkipWhen(Conditions.IsWindows, "Not on Windows"); }""")]
    [InlineData("""public void Runs() { try { Run(); } catch (InvalidOperationException) { Assert.Skip("Needs a server"); } }""")]
    [InlineData("""public void Runs() { Action skip = () => Assert.Skip("Deferred"); }""")]
    public async Task A_skip_under_a_condition_is_not_reported(string method)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.SkipSource("[Fact]", method));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("[Obsolete]")]
    public async Task A_skip_in_a_helper_method_is_not_reported(string attributes)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.SkipSource(attributes, """public static void RequireServer() { Assert.Skip("Needs a server"); }"""));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""new TheoryDataRow<int>(1) { Skip = "Broken row" }""", "new TheoryDataRow<int>(1) { Skip = \"Broken row\" }", "new TheoryDataRow { Skip = ... }")]
    [InlineData("""new TheoryDataRow<int>(1).WithSkip("Broken row")""", "new TheoryDataRow<int>(1).WithSkip(\"Broken row\")", "WithSkip")]
    [InlineData("""((TheoryDataRowBase)new TheoryDataRow<int>(1)).WithSkip("Broken row")""", "((TheoryDataRowBase)new TheoryDataRow<int>(1)).WithSkip(\"Broken row\")", "WithSkip")]
    [InlineData("""new TheoryDataRow<int>(1).WithTrait("Area", "Tours").WithSkip("Broken row")""", "new TheoryDataRow<int>(1).WithTrait(\"Area\", \"Tours\").WithSkip(\"Broken row\")", "WithSkip")]
    public async Task A_data_row_skipped_without_a_condition_is_reported(string row, string reported, string subject)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.DataRowSource(row));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        SkipAndDelayScenario.Text(diagnostic).ShouldBe(reported);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldStartWith(subject + " skips the test unconditionally", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""new TheoryDataRow<int>(1)""")]
    [InlineData("""new TheoryDataRow<int>(1) { Skip = "Needs Docker", SkipType = typeof(Conditions), SkipUnless = nameof(Conditions.HasDocker) }""")]
    [InlineData("""new TheoryDataRow<int>(1) { SkipType = typeof(Conditions), SkipWhen = nameof(Conditions.IsWindows) }.WithSkip("Not on Windows")""")]
    [InlineData("""new TheoryDataRow<int>(1).WithSkip(null)""")]
    [InlineData("""existing.WithSkip("Set by the caller")""")]
    public async Task A_data_row_that_runs_or_skips_under_a_condition_is_not_reported(string row)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.DataRowSource(row));

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
