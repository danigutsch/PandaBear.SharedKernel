namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests that verify-analyzer-policy keeps every rule of a protected family at its default severity.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class AnalyzerRuleFamilyPolicyTests
{
    private const string Source = "public static class Sample;\n";
    private const string LoweredConfig = "[*.cs]\ndotnet_diagnostic.SKSTYLE011.severity = none\n";

    [Fact]
    public async Task Every_way_to_lower_a_rule_of_the_family_is_reported()
    {
        // Arrange
        using var repository = await AnalyzerPolicyTestRepository.CreateProtectingFamily(
            string.Empty,
            (".editorconfig", LoweredConfig),
            ("src/Orders.csproj", "<Project>\n  <PropertyGroup>\n    <NoWarn>$(NoWarn);CA1062;SKSTYLE001</NoWarn>\n    <WarningsNotAsErrors>SKIO001</WarningsNotAsErrors>\n  </PropertyGroup>\n</Project>\n"),
            ("src/Hidden.cs", "#pragma warning disable CA1062, SKTEST017\npublic static class Hidden;\n"));

        // Act
        var result = await AnalyzerPolicyTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("- .editorconfig: Line 2: 'dotnet_diagnostic.SKSTYLE011.severity = none' lowers a protected rule.", StringComparison.Ordinal);
        result.StandardError.ShouldContain("- src/Orders.csproj: Line 3: NoWarn lowers a protected rule (SKSTYLE001).", StringComparison.Ordinal);
        result.StandardError.ShouldContain("- src/Orders.csproj: Line 4: WarningsNotAsErrors lowers a protected rule (SKIO001).", StringComparison.Ordinal);
        result.StandardError.ShouldContain("- src/Hidden.cs: Line 1: #pragma warning disable hides a protected rule (SKTEST017).", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_rules_and_raised_severities_are_accepted()
    {
        // Arrange
        using var repository = await AnalyzerPolicyTestRepository.CreateProtectingFamily(
            string.Empty,
            (".editorconfig", "[*.cs]\ndotnet_diagnostic.CA1062.severity = none\ndotnet_diagnostic.SKSTYLE011.severity = error\n"),
            ("src/Sample.cs", Source));

        // Act
        var result = await AnalyzerPolicyTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
    }

    [Fact]
    public async Task An_exception_covers_its_own_rule_in_its_own_file()
    {
        // Arrange
        using var repository = await AnalyzerPolicyTestRepository.CreateProtectingFamily(
            """{ "rule": "SKSTYLE011", "path": "src/.editorconfig", "reason": "The files are read from a fixed image." }""",
            ("src/.editorconfig", LoweredConfig + "dotnet_diagnostic.SKSTYLE020.severity = none\n"),
            (".editorconfig", LoweredConfig),
            ("src/Sample.cs", Source));

        // Act
        var result = await AnalyzerPolicyTestRepository.Run(repository);

        // Assert
        result.StandardError.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(static line => line[..line.IndexOf('\'', StringComparison.Ordinal)]).ShouldBe(
        [
            "- .editorconfig: Line 2: ",
            "- src/.editorconfig: Line 3: ",
        ]);
    }

    [Fact]
    public async Task An_exception_that_no_file_needs_is_reported()
    {
        // Arrange
        using var repository = await AnalyzerPolicyTestRepository.CreateProtectingFamily(
            """{ "rule": "SKSTYLE011", "path": ".editorconfig", "reason": "Fixed." }""",
            ("src/Sample.cs", Source));

        // Act
        var result = await AnalyzerPolicyTestRepository.Run(repository);

        // Assert
        result.StandardError.ShouldContain("$.analyzerPolicy.exceptions[0] (SKSTYLE011 in .editorconfig) matches no lowered rule. Remove it.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "rule": "CA1062", "path": ".editorconfig", "reason": "Other." }""", "exceptions[0].rule must be")]
    [InlineData("""{ "rule": "SK*", "path": ".editorconfig", "reason": "All." }""", "exceptions[0].rule must be")]
    [InlineData("""{ "rule": "SKIO001", "path": "src/*", "reason": "All." }""", "exceptions[0].path must be")]
    [InlineData("""{ "rule": "SKIO001", "path": ".editorconfig", "reason": " " }""", "exceptions[0].reason must explain")]
    public async Task An_exception_without_one_rule_one_file_and_a_reason_is_refused(string exception, string expected)
    {
        // Arrange
        using var repository = await AnalyzerPolicyTestRepository.CreateProtectingFamily(exception, ("src/Sample.cs", Source));

        // Act
        var result = await AnalyzerPolicyTestRepository.Run(repository);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain(expected, StringComparison.Ordinal);
    }
}
