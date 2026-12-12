using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE030, which allows <c>InternalsVisibleTo</c> grants only toward test assemblies.</summary>
public sealed class InternalsVisibleToAnalyzerTests
{
    [Fact]
    public async Task A_grant_from_a_project_item_is_reported_without_a_location()
    {
        // Act
        var diagnostics = await InternalsVisibleToScenario.Analyze(handWritten: null, InternalsVisibleToScenario.Generated("Sample.Infrastructure"));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Location.ShouldBe(Location.None);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        InternalsVisibleToScenario.Message(diagnostic).ShouldStartWith(
            "'Sample.Domain' grants InternalsVisibleTo to 'Sample.Infrastructure', which is not a test assembly", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hand_written_grant_is_reported_at_its_attribute()
    {
        // Act
        var diagnostics = await InternalsVisibleToScenario.Analyze(InternalsVisibleToScenario.HandWritten("Sample.Api"));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Location.SourceTree.ShouldNotBeNull().FilePath.ShouldBe("AssemblyInfo.cs");
        diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length)
            .ShouldBe("System.Runtime.CompilerServices.InternalsVisibleTo(\"Sample.Api\")");
        InternalsVisibleToScenario.Message(diagnostic).ShouldContain("'Sample.Api'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_grant_to_a_non_test_assembly_is_reported_once()
    {
        // Act
        var diagnostics = await InternalsVisibleToScenario.Analyze(
            InternalsVisibleToScenario.HandWritten("Sample.Api"),
            InternalsVisibleToScenario.Generated("Sample.Infrastructure", "Sample.Domain.Tests", "Sample.Worker"));

        // Assert
        string[] targets = [.. diagnostics.Select(static diagnostic => InternalsVisibleToScenario.Message(diagnostic).Split('\'')[3]).Order(StringComparer.Ordinal)];
        targets.ShouldBe(["Sample.Api", "Sample.Infrastructure", "Sample.Worker"]);
    }

    [Theory]
    [InlineData("Sample.Infrastructure, PublicKey=0024000004800000940000000602000000240000525341310004000001000100")]
    [InlineData("Sample.Infrastructure,PublicKey=00240000048000009400")]
    public async Task A_public_key_suffix_is_not_part_of_the_reported_name(string grant)
    {
        // Act
        var diagnostics = await InternalsVisibleToScenario.Analyze(InternalsVisibleToScenario.HandWritten(grant));

        // Assert
        InternalsVisibleToScenario.Message(diagnostics.ShouldHaveSingleItem()).ShouldContain("to 'Sample.Infrastructure', which", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Sample.Domain.Tests")]
    [InlineData("Sample.Domain.Tests.Unit")]
    [InlineData("Sample.Domain.Tests.Integration")]
    [InlineData("Sample.Custody.Tests.Component")]
    [InlineData("Sample.Inventory.Tool.Tests.Component")]
    [InlineData("Sample.Domain.UnitTests")]
    [InlineData("Sample.Domain.GeneratorTests")]
    [InlineData("Sample.ArchitectureTests")]
    [InlineData("DynamicProxyGenAssembly2")]
    [InlineData("Sample.Domain.Tests, PublicKey=0024000004800000940000000602000000240000525341310004000001000100")]
    public async Task A_grant_to_a_test_assembly_is_allowed(string grant)
    {
        // Act
        var hand = await InternalsVisibleToScenario.Analyze(InternalsVisibleToScenario.HandWritten(grant));
        var item = await InternalsVisibleToScenario.Analyze(handWritten: null, InternalsVisibleToScenario.Generated(grant));

        // Assert
        hand.ShouldBeEmpty();
        item.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Sample.Testing")]
    [InlineData("Sample.Domain.Testing")]
    [InlineData("Sample.TestHost")]
    [InlineData("Sample.Contests.Api")]
    public async Task A_test_support_or_host_assembly_is_not_a_test_assembly_by_default(string target)
    {
        // Act
        var diagnostics = await InternalsVisibleToScenario.Analyze(InternalsVisibleToScenario.HandWritten(target));

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("Sample.Contests")]
    [InlineData("Sample.Protests")]
    [InlineData("sample.domain.tests")]
    [InlineData("Sample.tests.Api")]
    public async Task A_name_that_differs_from_the_patterns_in_case_is_not_a_test_assembly(string target)
    {
        // Act
        var hand = await InternalsVisibleToScenario.Analyze(InternalsVisibleToScenario.HandWritten(target));
        var item = await InternalsVisibleToScenario.Analyze(handWritten: null, InternalsVisibleToScenario.Generated(target));

        // Assert
        InternalsVisibleToScenario.Message(hand.ShouldHaveSingleItem()).ShouldContain($"'{target}'", StringComparison.Ordinal);
        InternalsVisibleToScenario.Message(item.ShouldHaveSingleItem()).ShouldContain($"'{target}'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_configured_pattern_matches_its_own_case()
    {
        // Arrange
        var config = InternalsVisibleToScenario.EditorConfig("*.tests");

        // Act
        var allowed = await InternalsVisibleToScenario.Analyze(InternalsVisibleToScenario.HandWritten("sample.domain.tests"), config: config);
        var reported = await InternalsVisibleToScenario.Analyze(InternalsVisibleToScenario.HandWritten("Sample.Domain.Tests"), config: config);

        // Assert
        allowed.ShouldBeEmpty();
        reported.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_grant_compiled_into_a_net_module_is_reported_without_a_location()
    {
        // Act
        var diagnostics = await InternalsVisibleToScenario.Analyze(handWritten: null, module: InternalsVisibleToScenario.HandWritten("Sample.Infrastructure"));

        // Assert
        diagnostics.ShouldHaveSingleItem().Location.ShouldBe(Location.None);
    }

    [Theory]
    [InlineData("*.Testing,Sample.TestHost")]
    [InlineData(" *.Testing , Sample.TestHost,,")]
    public async Task Configured_patterns_replace_the_default_test_assembly_names(string patterns)
    {
        // Arrange
        string[] configs = [InternalsVisibleToScenario.EditorConfig(patterns), InternalsVisibleToScenario.GlobalConfig(patterns)];

        foreach (var config in configs)
        {
            // Act
            var allowed = await InternalsVisibleToScenario.Analyze(
                InternalsVisibleToScenario.HandWritten("Sample.Domain.Testing"), InternalsVisibleToScenario.Generated("Sample.TestHost"), config);
            var replaced = await InternalsVisibleToScenario.Analyze(InternalsVisibleToScenario.HandWritten("Sample.Domain.Tests"), config: config);

            // Assert
            allowed.ShouldBeEmpty();
            InternalsVisibleToScenario.Message(replaced.ShouldHaveSingleItem()).ShouldContain("'Sample.Domain.Tests'", StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" , ")]
    public async Task An_empty_configured_list_keeps_the_default_test_assembly_names(string patterns)
    {
        // Act
        var diagnostics = await InternalsVisibleToScenario.Analyze(
            InternalsVisibleToScenario.HandWritten("Sample.Domain.Tests"),
            InternalsVisibleToScenario.Generated("Sample.Infrastructure"),
            InternalsVisibleToScenario.EditorConfig(patterns));

        // Assert
        diagnostics.ShouldHaveSingleItem().Location.ShouldBe(Location.None);
    }

    [Fact]
    public async Task A_project_without_grants_reports_nothing()
    {
        // Act
        var diagnostics = await InternalsVisibleToScenario.Analyze(
            "[assembly: System.Reflection.AssemblyMetadata(\"InternalsVisibleTo\", \"Sample.Infrastructure\")]",
            InternalsVisibleToScenario.Generated());

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
