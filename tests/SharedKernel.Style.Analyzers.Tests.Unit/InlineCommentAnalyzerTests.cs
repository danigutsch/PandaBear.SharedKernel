using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE031, which forbids comments inside bodies.</summary>
public sealed class InlineCommentAnalyzerTests
{
    [Theory]
    [InlineData("int Count(int[] items)\n    {\n        // Count the items.\n        return items.Length;\n    }", "// Count the items.")]
    [InlineData("int Count(int[] items)\n    {\n        return items.Length; // Count the items.\n    }", "// Count the items.")]
    [InlineData("int Count(int[] items)\n    {\n        /* Count the items. */\n        return items.Length;\n    }", "/* Count the items. */")]
    [InlineData("int Count(int[] items) =>\n        // Count the items.\n        items.Length;", "// Count the items.")]
    [InlineData("int Count(int[] items)\n    {\n        return items.Length;\n        // Nothing follows.\n    }", "// Nothing follows.")]
    [InlineData("int Count(int[] items)\n    {\n        Func<int> local = () =>\n        {\n            // Count the items.\n            return items.Length;\n        };\n        return local();\n    }", "// Count the items.")]
    [InlineData("int Count(int[] items)\n    {\n        try\n        {\n            return items.Length;\n        }\n        catch (InvalidOperationException)\n        {\n            // Count nothing.\n            return 0;\n        }\n    }", "// Count nothing.")]
    public async Task A_comment_inside_a_body_is_reported(string member, string comment)
    {
        // Act
        var diagnostics = await InlineCommentScenario.Analyze(InlineCommentScenario.Source(member));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        JustificationRuleScenario.Text(diagnostic).ShouldBe(comment);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData("// Act, Assert", 0)]
    [InlineData("// Act: the second read hits the cache", 0)]
    [InlineData("// Act & Assert", 1)]
    [InlineData("// Act, then count", 1)]
    public async Task The_phase_markers_that_the_testing_rules_accept_are_allowed(string comment, int reported)
    {
        // Arrange
        var source = InlineCommentScenario.Source($"int Count(int[] items)\n    {{\n        {comment}\n        return items.Length;\n    }}");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        diagnostics.Length.ShouldBe(reported);
    }

    [Fact]
    public async Task A_comment_in_an_accessor_or_an_initializer_is_reported()
    {
        // Arrange
        const string source = """
            public sealed class Settings
            {
                private readonly int[] _sizes =
                [
                    // The default sizes.
                    1,
                    2,
                ];

                public int Total
                {
                    get
                    {
                        // Add them up.
                        return _sizes.Length;
                    }
                }
            }
            """;

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        diagnostics.Select(JustificationRuleScenario.Text).ShouldBe(["// The default sizes.", "// Add them up."]);
    }

    [Fact]
    public async Task A_block_of_consecutive_comment_lines_is_reported_once_at_its_first_line()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n        // Count the items.\n        // Then return them.\n        //\n        // Really.\n        return items.Length;\n    }");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        JustificationRuleScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe("// Count the items.");
    }

    [Fact]
    public async Task Comments_separated_by_code_are_reported_separately()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n        // First.\n        var length = items.Length;\n        // Second.\n        return length;\n    }");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        diagnostics.Select(JustificationRuleScenario.Text).ShouldBe(["// First.", "// Second."]);
    }

    [Theory]
    [InlineData("int Count(int[] items)\n    {\n        // Arrange\n        var length = items.Length;\n        // Act\n        // Assert\n        return length;\n    }")]
    [InlineData("int Count(int[] items)\n    {\n        // arrange\n        return items.Length;\n    }")]
    [InlineData("string Pattern()\n    {\n        // lang=regex\n        return \"[a-z]+\";\n    }")]
    [InlineData("int Count(int[] items)\n    {\n        //\n        return items.Length;\n    }")]
    [InlineData("int Count(int[] items)\n    {\n        try { return items.Length; }\n        catch (InvalidOperationException) { // The count is optional here.\n        }\n        return 0;\n    }")]
    [InlineData("int Count(int[] items)\n    {\n        try { return items.Length; }\n        catch (InvalidOperationException) { } // The count is optional here.\n        return 0;\n    }")]
    [InlineData("int Count(int[] items) // Counts items.\n    {\n        return items.Length;\n    }")]
    public async Task A_marker_a_hint_or_a_comment_outside_the_body_is_not_reported(string member)
    {
        // Act
        var diagnostics = await InlineCommentScenario.Analyze(InlineCommentScenario.Source(member));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_documentation_comment_a_header_and_a_comment_between_members_are_not_reported()
    {
        // Arrange
        const string source = """
            // The file header.
            /// <summary>Counts.</summary>
            public static class Counter
            {
                // A note between members.
                private const int Offset = 0;

                /// <summary>Counts items.</summary>
                /// <param name="items">The items.</param>
                /// <returns>The count.</returns>
                public static int Count(int[] items)
                {
                    return items.Length + Offset;
                }
            }
            """;

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_comment_that_ends_a_pragma_line_is_not_reported()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n#pragma warning disable CS0168 // The variable documents the shape.\n        int unused;\n#pragma warning restore CS0168\n        return items.Length;\n    }");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_allowed_texts_are_configurable_and_replace_the_defaults()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n        // Given\n        // Arrange\n        return items.Length;\n    }");
        var options = ImmutableDictionary<string, string>.Empty.Add("sharedkernel_style_inline_comment_allowed", "given, when,then");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source, options);

        // Assert
        JustificationRuleScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe("// Arrange");
    }

    [Fact]
    public async Task A_comment_above_a_top_level_statement_is_reported()
    {
        // Arrange
        const string source = "using System;\n\n// Say hello.\nConsole.WriteLine(\"hi\");\n";

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source, program: true);

        // Assert
        JustificationRuleScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe("// Say hello.");
    }

    [Fact]
    public async Task A_comment_between_top_level_statements_is_reported()
    {
        // Arrange
        const string source = "using System;\n\nConsole.WriteLine(1);\n// Then two.\nConsole.WriteLine(2);\n";

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source, program: true);

        // Assert
        JustificationRuleScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe("// Then two.");
    }

    [Fact]
    public async Task A_justified_comment_or_a_marker_above_a_top_level_statement_is_not_reported()
    {
        // Arrange
        const string source = "using System;\n\n// WHY: The console is the only sink here.\nConsole.WriteLine(1);\n// Act\nConsole.WriteLine(2);\n";

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source, program: true);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("// Copyright header.\nusing System;\n\nConsole.WriteLine(1);\n")]
    [InlineData("// Copyright header.\nSystem.Console.WriteLine(1);\n")]
    public async Task A_file_header_above_the_first_using_or_statement_is_not_reported(string source)
    {
        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source, program: true);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("// WHY: The provider reports the end of the stay as exclusive.")]
    [InlineData("// WORKAROUND: The client drops the time zone; remove when it is fixed upstream.")]
    [InlineData("//WHY:The reason without spaces.")]
    [InlineData("/* WHY: A block comment with a reason. */")]
    public async Task A_comment_with_a_justifying_prefix_and_a_reason_is_not_reported(string comment)
    {
        // Arrange
        var source = InlineCommentScenario.Source($"int Count(int[] items)\n    {{\n        {comment}\n        return items.Length;\n    }}");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        diagnostics.Select(JustificationRuleScenario.Text).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("// WHY:")]
    [InlineData("// WHY:   ")]
    [InlineData("// why: lower case is not the prefix.")]
    [InlineData("// WHY The colon is missing.")]
    [InlineData("// WHYNOT: Only the exact prefix counts.")]
    [InlineData("// NOTE: Another prefix is not configured.")]
    public async Task A_comment_without_a_complete_justifying_prefix_is_reported(string comment)
    {
        // Arrange
        var source = InlineCommentScenario.Source($"int Count(int[] items)\n    {{\n        {comment}\n        return items.Length;\n    }}");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_lines_that_continue_a_justified_comment_are_not_reported()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n        // WHY: The provider reports the end exclusive,\n        // so a one-night stay has equal dates,\n        //\n        // and the next line is the same reason.\n        return items.Length;\n    }");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        diagnostics.Select(JustificationRuleScenario.Text).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_comment_after_a_justified_comment_and_code_is_reported_again()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n        // WHY: The reason.\n        var length = items.Length;\n        // Then count.\n        return length;\n    }");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source);

        // Assert
        JustificationRuleScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe("// Then count.");
    }

    [Fact]
    public async Task The_justifying_prefixes_are_configurable_and_replace_the_defaults()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n        // NOTE: Allowed here.\n        var length = items.Length;\n        // WHY: No longer allowed.\n        return length;\n    }");
        var options = ImmutableDictionary<string, string>.Empty.Add("sharedkernel_style_inline_comment_prefixes", "NOTE:, SAFETY");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source, options);

        // Assert
        JustificationRuleScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe("// WHY: No longer allowed.");
    }

    [Fact]
    public async Task Generated_code_is_not_reported()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n        // Count the items.\n        return items.Length;\n    }");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source, path: "Counter.g.cs");

        // Assert
        diagnostics.Select(JustificationRuleScenario.Text).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_rule_is_disabled_until_it_is_configured()
    {
        // Arrange
        var source = InlineCommentScenario.Source("int Count(int[] items)\n    {\n        // Count the items.\n        return items.Length;\n    }");

        // Act
        var diagnostics = await InlineCommentScenario.Analyze(source, severity: ReportDiagnostic.Default);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
