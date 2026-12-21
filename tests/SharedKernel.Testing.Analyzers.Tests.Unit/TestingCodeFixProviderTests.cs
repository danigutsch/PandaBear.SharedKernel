extern alias testingcodefixes;

using System.Collections.Immutable;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests the code actions TestingCodeFixProvider offers for the testing diagnostics, and the diagnostics it advertises as fixable.</summary>
public sealed class TestingCodeFixProviderTests
{
    private const string WarningSuppressionDiagnosticId = TestingDiagnosticIds.TestMethodWarningSuppression;
    private const string XunitMethodNamingDiagnosticId = TestingDiagnosticIds.XunitTestMethodNaming;
    private const string XunitRequiredTraitDiagnosticId = TestingDiagnosticIds.XunitTestMethodRequiredTrait;
    private const string XunitHelperMethodDiagnosticId = TestingDiagnosticIds.XunitTestClassHelperMethod;
    private const string XunitSerialJustificationDiagnosticId = TestingDiagnosticIds.XunitSerialCollectionJustification;
    private const string XunitAssertionWrapperDiagnosticId = TestingDiagnosticIds.XunitAssertionWrapper;
    private const string XunitTraitConstantUsageDiagnosticId = TestingDiagnosticIds.XunitTraitConstantUsage;
    private const string AssertionUserMessageOverloadDiagnosticId = TestingDiagnosticIds.AssertionUserMessageOverload;

    [Theory]
    [InlineData(TestingDiagnosticIds.XunitArrangeActAssertMarkers)]
    [InlineData(TestingDiagnosticIds.XunitTryFinallyCleanup)]
    public async Task Analyzer_only_diagnostics_do_not_offer_code_actions(string diagnosticId)
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class SampleTests
            {
                public void Sample()
                {
                }
            }
            """;
        var scenario = await TestingCodeFixScenario.Reported(source, diagnosticId, "Sample()");

        // Act
        var codeActions = await scenario.GetCodeActions();
        var fixableDiagnosticIds = scenario.Provider.FixableDiagnosticIds;

        // Assert
        fixableDiagnosticIds.ShouldNotContain(diagnosticId);
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Test_naming_fix_renames_method_and_reference_correctly()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void CreatesATourWhenTheRequestIsValid()
                {
                }

                public void Execute()
                {
                    CreatesATourWhenTheRequestIsValid();
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitMethodNamingDiagnosticId, "CreatesATourWhenTheRequestIsValid()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldReplace("CreatesATourWhenTheRequestIsValid()", "Creates_a_tour_when_the_request_is_valid()");
    }

    [Fact]
    public async Task Test_naming_fix_converts_title_cased_segments_to_sentence_style()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Some_Title()
                {
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitMethodNamingDiagnosticId, "Some_Title()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldReplace("Some_Title()", "Some_title()");
    }

    [Fact]
    public async Task Test_naming_fix_is_not_offered_when_target_name_would_conflict_with_existing_method()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void CreatesATourWhenTheRequestIsValid()
                {
                }

                public void Creates_a_tour_when_the_request_is_valid()
                {
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitMethodNamingDiagnosticId, "CreatesATourWhenTheRequestIsValid()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Test_naming_fix_is_not_offered_when_target_name_would_conflict_with_existing_property()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void CreatesATourWhenTheRequestIsValid()
                {
                }

                public string Creates_a_tour_when_the_request_is_valid { get; } = string.Empty;
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitMethodNamingDiagnosticId, "CreatesATourWhenTheRequestIsValid()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Test_naming_fix_is_not_offered_when_name_cannot_be_safely_split()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Tour()
                {
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitMethodNamingDiagnosticId, "Tour()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Test_naming_fix_splits_acronym_and_digits_into_underscore_form()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void UsesHTTP2TimeoutFallback()
                {
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitMethodNamingDiagnosticId, "UsesHTTP2TimeoutFallback()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldReplace("UsesHTTP2TimeoutFallback", "Uses_HTTP2_timeout_fallback()");
    }

    [Fact]
    public void Fix_all_is_not_advertised_for_testing_code_fixes()
    {
        // Arrange
        var provider = new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider();

        // Act
        var supportedScopes = provider.GetFixAllProvider().GetSupportedFixAllScopes();

        // Assert
        supportedScopes.ShouldBeEmpty();
    }

    [Fact]
    public void Provider_advertises_warning_suppression_diagnostic()
    {
        // Arrange
        var provider = new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider();

        // Act
        var fixableDiagnosticIds = provider.FixableDiagnosticIds;

        // Assert
        fixableDiagnosticIds.ShouldContain(WarningSuppressionDiagnosticId);
    }

    [Fact]
    public async Task Warning_suppression_fix_removes_pragma_directive()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Uses_local_warning_suppression()
                {
                    #pragma warning disable CA1822
                    var value = 42;
                    Assert.Equal(42, value);
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, WarningSuppressionDiagnosticId, "#pragma warning disable CA1822");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.UpdatedText.ShouldNotContain("#pragma warning disable CA1822", StringComparison.Ordinal);
        fix.UpdatedText.ShouldContain("var value = 42;", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Required_trait_fix_adds_configured_trait_to_method()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                }
            }
            """;
        var properties = ImmutableDictionary<string, string?>.Empty
            .Add("TraitName", "Category")
            .Add("TraitValue", "Smoke");

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitRequiredTraitDiagnosticId,
            "Creates_a_tour_when_the_request_is_valid()",
            properties);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.UpdatedText.ShouldContain("[global::Xunit.Trait(\"Category\", \"Smoke\")]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Required_trait_fix_is_not_offered_when_diagnostic_lacks_trait_properties()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitRequiredTraitDiagnosticId,
            "Creates_a_tour_when_the_request_is_valid()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public void Provider_advertises_serial_justification_diagnostic()
    {
        // Arrange
        var provider = new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider();

        // Act
        var fixableDiagnosticIds = provider.FixableDiagnosticIds;

        // Assert
        fixableDiagnosticIds.ShouldContain(XunitSerialJustificationDiagnosticId);
    }

    [Fact]
    public void Provider_advertises_assertion_wrapper_diagnostic()
    {
        // Arrange
        var provider = new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider();

        // Act
        var fixableDiagnosticIds = provider.FixableDiagnosticIds;

        // Assert
        fixableDiagnosticIds.ShouldContain(XunitAssertionWrapperDiagnosticId);
    }

    [Fact]
    public void Provider_advertises_trait_constant_usage_diagnostic()
    {
        // Arrange
        var provider = new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider();

        // Act
        var fixableDiagnosticIds = provider.FixableDiagnosticIds;

        // Assert
        fixableDiagnosticIds.ShouldContain(XunitTraitConstantUsageDiagnosticId);
    }

    [Fact]
    public void Provider_advertises_helper_method_diagnostic()
    {
        // Arrange
        var provider = new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider();

        // Act
        var fixableDiagnosticIds = provider.FixableDiagnosticIds;

        // Assert
        fixableDiagnosticIds.ShouldContain(XunitHelperMethodDiagnosticId);
    }

    [Fact]
    public void Provider_advertises_user_message_overload_diagnostic()
    {
        // Arrange
        var provider = new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider();

        // Act
        var fixableDiagnosticIds = provider.FixableDiagnosticIds;

        // Assert
        fixableDiagnosticIds.ShouldContain(AssertionUserMessageOverloadDiagnosticId);
    }

    [Fact]
    public async Task Helper_method_fix_moves_static_helper_to_dedicated_document()
    {
        // Arrange
        var source = """
            using System.Linq;

            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    var id = CreateTourId();
                }

                /// <summary>
                /// Creates a stable tour id.
                /// </summary>
                private static int CreateTourId()
                {
                    return 42;
                }
            }
            """.ReplaceLineEndings("\r\n");

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "private static int CreateTourId()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        var helperDocumentText = await fix.DocumentText("TourLoaderTestsHelpers.cs");
        fix.ShouldReplace("private static int CreateTourId()", "var id = TourLoaderTestsHelpers.CreateTourId();");
        helperDocumentText.ShouldNotContain("\r\n", StringComparison.Ordinal);
        helperDocumentText.ShouldContain("using System.Linq;", StringComparison.Ordinal);
        helperDocumentText.ShouldContain("namespace Demo;", StringComparison.Ordinal);
        helperDocumentText.ShouldContain("/// <summary>", StringComparison.Ordinal);
        helperDocumentText.ShouldContain("/// Creates a stable tour id.", StringComparison.Ordinal);
        helperDocumentText.ShouldContain("internal static class TourLoaderTestsHelpers", StringComparison.Ordinal);
        helperDocumentText.ShouldContain("internal static int CreateTourId()", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Helper_method_fix_moves_implicit_private_static_helper_to_dedicated_document()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_uses_implicit_private_helper()
                {
                    var id = CreateTourId();
                }

                static int CreateTourId()
                {
                    return 42;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "static int CreateTourId()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        var helperDocumentText = await fix.DocumentText("TourLoaderTestsHelpers.cs");
        fix.ShouldReplace("static int CreateTourId()", "var id = TourLoaderTestsHelpers.CreateTourId();");
        helperDocumentText.ShouldContain("internal static int CreateTourId()", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Helper_method_fix_preserves_verbatim_identifier_invocation()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_uses_keyword_name()
                {
                    var id = @switch();
                }

                private static int @switch()
                {
                    return 42;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "private static int @switch()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        var helperDocumentText = await fix.DocumentText("TourLoaderTestsHelpers.cs");
        fix.ShouldReplace("private static int @switch()", "var id = TourLoaderTestsHelpers.@switch();");
        helperDocumentText.ShouldContain("internal static int @switch()", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Helper_method_fix_preserves_extern_alias_header()
    {
        // Arrange
        const string source = """
            extern alias helpers;

            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Xunit.Fact]
                public void Creates_a_tour_when_the_request_uses_alias_header()
                {
                    var id = CreateTourId();
                }

                private static int CreateTourId()
                {
                    return 42;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            CodeFixTestWorkspace.Create(source, includeDefaultUsings: false),
            XunitHelperMethodDiagnosticId,
            "private static int CreateTourId()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        var helperDocumentText = await fix.DocumentText("TourLoaderTestsHelpers.cs");
        helperDocumentText.ShouldContain("extern alias helpers;", StringComparison.Ordinal);
        helperDocumentText.ShouldContain("namespace Demo;", StringComparison.Ordinal);
        helperDocumentText.ShouldContain("internal static int CreateTourId()", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Helper_method_fix_preserves_block_scoped_namespace()
    {
        // Arrange
        const string source = """
            namespace Demo
            {
                public sealed class TourLoaderTests
                {
                    [Fact]
                    public void Creates_a_tour_when_the_request_is_valid()
                    {
                        var id = CreateTourId();
                    }

                    private static int CreateTourId()
                    {
                        return 42;
                    }
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "private static int CreateTourId()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        var helperDocumentText = await fix.DocumentText("TourLoaderTestsHelpers.cs");
        var normalizedHelperDocumentText = helperDocumentText.ReplaceLineEndings("\n");
        helperDocumentText.ShouldNotContain("\r\n", StringComparison.Ordinal);
        normalizedHelperDocumentText.ShouldContain("namespace Demo\n{", StringComparison.Ordinal);
        normalizedHelperDocumentText.ShouldNotContain("namespace Demo;", StringComparison.Ordinal);
        normalizedHelperDocumentText.ShouldContain("internal static class TourLoaderTestsHelpers", StringComparison.Ordinal);
        normalizedHelperDocumentText.ShouldContain("internal static int CreateTourId()", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Helper_method_fix_is_not_offered_for_instance_helper()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    var id = CreateTourId();
                }

                private int CreateTourId()
                {
                    return 42;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "private int CreateTourId()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Helper_method_fix_is_not_offered_when_static_helper_uses_test_class_member()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                private static readonly int Seed = 42;

                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    var id = CreateTourId();
                }

                private static int CreateTourId()
                {
                    return Seed;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "private static int CreateTourId()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Helper_method_fix_is_not_offered_for_non_private_static_helper()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    var id = CreateTourId();
                }

                internal static int CreateTourId()
                {
                    return 42;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "internal static int CreateTourId()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Helper_method_fix_is_not_offered_when_helper_file_exists()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    var id = CreateTourId();
                }

                private static int CreateTourId()
                {
                    return 42;
                }
            }
            """;

        using var tempDirectory = new TemporaryDirectory();
        var sourcePath = Path.Combine(tempDirectory.Path, "TourLoaderTests.cs");
        var helperFilePath = Path.Combine(tempDirectory.Path, "TourLoaderTestsHelpers.cs");
        await File.WriteAllTextAsync(helperFilePath, string.Empty, TestContext.Current.CancellationToken);
        var scenario = await TestingCodeFixScenario.Reported(
            CodeFixTestWorkspace.Create(source, filePath: sourcePath),
            XunitHelperMethodDiagnosticId,
            "private static int CreateTourId()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("var reference = (System.Func<int>)CreateTourId;", "private static int CreateTourId()")]
    [InlineData("var name = nameof(CreateTourId);", "private static int CreateTourId()")]
    [InlineData("var id = TourLoaderTests.CreateTourId();", "private static int CreateTourId()")]
    [InlineData("var id = CreateTourId<int>();", "private static T CreateTourId<T>()")]
    public async Task Helper_method_fix_is_not_offered_for_non_rewriteable_helper_reference(
        string helperUsage,
        string helperDeclaration)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    {{helperUsage}}
                }

                {{helperDeclaration}}
                {
                    return default!;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            helperDeclaration);

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Helper_method_fix_is_not_offered_when_same_named_invocation_binds_to_another_symbol()
    {
        // Arrange
        const string source = """
            using static Demo.OtherTourHelpers;

            namespace Demo;

            public sealed class CreateTourId;

            public static class OtherTourHelpers
            {
                public static int CreateTourId()
                {
                    return 7;
                }
            }

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    var id = CreateTourId();
                }

                private static int CreateTourId(string value)
                {
                    return 42;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "private static int CreateTourId(string value)");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Helper_method_fix_keeps_scanning_after_same_named_non_invocation_binds_to_another_symbol()
    {
        // Arrange
        const string source = """
            using static Demo.OtherTourHelpers;

            namespace Demo;

            public static class OtherTourHelpers
            {
                public static int CreateTourId()
                {
                    return 7;
                }
            }

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    var type = typeof(CreateTourId);
                    var id = OtherTourHelpers.CreateTourId();
                }

                private static int CreateTourId(string value)
                {
                    return 42;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "private static int CreateTourId(string value)");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Helper_method_fix_is_offered_when_nameof_binds_to_another_symbol()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class CreateTourId;

            public sealed class TourLoaderTests
            {
                [Fact]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                    var name = nameof(CreateTourId);
                    var id = CreateTourId("tour");
                }

                private static int CreateTourId(string value)
                {
                    return 42;
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitHelperMethodDiagnosticId,
            "private static int CreateTourId(string value)");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Trait_constant_fix_replaces_literal_with_configured_constant()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Testing
            {
                public static class TestTraitNames
                {
                    public const string CategoryName = "Category";
                }
            }

            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                [Trait("Category", "Smoke")]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                }
            }
            """;
        var scenario = await TestingCodeFixScenario.AnalyzerReported(source, XunitTraitConstantUsageDiagnosticId);

        scenario.Diagnostic.Properties["Replacement"].ShouldBe("global::SharedKernel.Testing.TestTraitNames.CategoryName");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.UpdatedText.ShouldContain("[Trait(global::SharedKernel.Testing.TestTraitNames.CategoryName, \"Smoke\")]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Trait_constant_fix_is_not_offered_when_replacement_property_is_missing()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoaderTests
            {
                [Fact]
                [Trait("Category", "Smoke")]
                public void Creates_a_tour_when_the_request_is_valid()
                {
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitTraitConstantUsageDiagnosticId,
            "\"Category\"");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Assert.All(new[] { 1 }, value => Assert.True(value > 0))", "(new[] { 1 }).ShouldAllSatisfy(value => Assert.True(value > 0))")]
    [InlineData("Assert.Contains(new[] { 1 }, value => value > 0)", "(new[] { 1 }).ShouldContain(value => value > 0)")]
    [InlineData("Assert.Contains(1, new[] { 1 })", "(new[] { 1 }).ShouldContain(1)")]
    [InlineData("Assert.Contains(\"a\", new[] { \"A\" }, StringComparer.OrdinalIgnoreCase)", "(new[] { \"A\" }).ShouldContain(\"a\", StringComparer.OrdinalIgnoreCase)")]
    [InlineData("Assert.DoesNotContain(2, new[] { 1 })", "(new[] { 1 }).ShouldNotContain(2)")]
    [InlineData("Assert.Empty(Array.Empty<int>())", "Array.Empty<int>().ShouldBeEmpty()")]
    [InlineData("Assert.True(true)", "(true).ShouldBeTrue()")]
    [InlineData("Assert.True(true, \"message\")", "(true).ShouldBeTrue(\"message\")")]
    [InlineData("Assert.False(false)", "(false).ShouldBeFalse()")]
    [InlineData("Assert.False(false, \"message\")", "(false).ShouldBeFalse(\"message\")")]
    [InlineData("Assert.InRange(2, 1, 3)", "(2).ShouldBeInRange(1, 3)")]
    [InlineData("Assert.NotEmpty(new[] { 1 })", "(new[] { 1 }).ShouldNotBeEmpty()")]
    [InlineData("Assert.NotEqual(1, 2)", "(2).ShouldNotBe(1)")]
    [InlineData("Assert.NotEqual(\"a\", \"b\", StringComparer.Ordinal)", "(\"b\").ShouldNotBe(\"a\", StringComparer.Ordinal)")]
    [InlineData("Assert.NotNull(new object())", "(new object()).ShouldNotBeNull()")]
    [InlineData("Assert.Null(default(object))", "(default(object)).ShouldBeNull()")]
    [InlineData("Assert.Same(new object(), new object())", "(new object()).ShouldBeSameAs(new object())")]
    [InlineData("Assert.Single(new[] { 1 })", "(new[] { 1 }).ShouldHaveSingleItem()")]
    [InlineData("Assert.Equal(\"a\", \"A\", ignoreCase: true)", "(\"A\").ShouldBe(\"a\", System.StringComparer.OrdinalIgnoreCase)")]
    [InlineData("Assert.Equal(\"a\", \"A\", ignoreCase: false)", "(\"A\").ShouldBe(\"a\", System.StringComparer.Ordinal)")]
    [InlineData("Assert.Equal(\"a\", \"A\", ignoreCase: compareCase)", "(\"A\").ShouldBe(\"a\", (compareCase) ? System.StringComparer.OrdinalIgnoreCase : System.StringComparer.Ordinal)")]
    [InlineData("Assert.Equal(true, compareCase)", "compareCase.ShouldBe(true)")]
    public async Task Assertion_wrapper_fix_rewrites_supported_assertions(string assertion, string expectedRewrite)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public sealed class AssertionWrapperTests
            {
                public void Execute(bool compareCase)
                {
                    {{assertion}};
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.AssertionWrapper(source, assertion);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.UpdatedText.ShouldContain("using SharedKernel.Testing.Assertions;", StringComparison.Ordinal);
        fix.UpdatedText.ShouldContain(expectedRewrite, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Assertion_wrapper_fix_is_not_offered_for_unsupported_assertions()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class AssertionWrapperTests
            {
                public void Execute()
                {
                    Assert.Multiple(() => Assert.True(true));
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitAssertionWrapperDiagnosticId, "Assert.Multiple");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Assertion_wrapper_fix_is_not_offered_for_positional_equal_ignore_case()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class AssertionWrapperTests
            {
                public void Execute()
                {
                    Assert.Equal("a", "A", true);
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitAssertionWrapperDiagnosticId, "Assert.Equal");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Assertion_wrapper_fix_is_not_offered_for_single_predicate_overload()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class AssertionWrapperTests
            {
                public void Execute()
                {
                    Assert.Single(new[] { 1 }, value => value > 0);
                }
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(source, XunitAssertionWrapperDiagnosticId, "Assert.Single");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Serial_justification_fix_adds_placeholder_attribute_to_collection_class()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [global::Xunit.CollectionDefinition("Serial database", DisableParallelization = true)]
            public sealed class SerialDatabaseCollection
            {
            }
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitSerialJustificationDiagnosticId,
            "SerialDatabaseCollection");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldAddSerialJustification();
        fix.UpdatedText.ShouldContain("[global::Xunit.CollectionDefinition(\"Serial database\", DisableParallelization = true)]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Serial_justification_fix_adds_placeholder_attribute_to_collection_record()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [global::Xunit.CollectionDefinition("Serial database", DisableParallelization = true)]
            public sealed record SerialDatabaseCollection;
            """;

        var scenario = await TestingCodeFixScenario.Reported(
            source,
            XunitSerialJustificationDiagnosticId,
            "SerialDatabaseCollection");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldAddSerialJustification();
        fix.UpdatedText.ShouldContain("public sealed record SerialDatabaseCollection;", StringComparison.Ordinal);
    }

}
