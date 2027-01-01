using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the in-memory workspace for analyzer and code fix tests.</summary>
[TestScope(TestScope.Unit)]
public sealed class CodeFixWorkspaceTests
{
    [Fact]
    public async Task A_code_fix_changes_the_document_at_the_diagnostic_marker()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("public sealed class Broken { }");
        var diagnostic = await workspace.CreateDocumentDiagnostic(ReplacingCodeFix.Id, "Broken");
        var actions = await workspace.GetCodeActions(new ReplacingCodeFix(), diagnostic);
        var action = actions.ShouldHaveSingleItem();

        // Act
        await workspace.ApplyCodeAction(action);

        // Assert
        var text = await workspace.GetDocumentText();
        var diagnostics = await workspace.GetCompilationDiagnostics();
        text.ShouldBe(CodeFixWorkspaceOptions.CommonUsings + "public sealed class Fixed { }");
        diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public async Task Added_documents_get_the_default_usings_and_can_carry_the_diagnostic()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("public sealed class Main { }", new CodeFixWorkspaceOptions { DefaultUsings = "using System;\n" });
        var other = workspace.AddDocument("public sealed class Other { }", "Other.cs");
        var diagnostic = await workspace.CreateDocumentDiagnostic(ReplacingCodeFix.Id, "Other.cs", "Other");
        var actions = await workspace.GetCodeActions(new ReplacingCodeFix(), diagnostic);
        var action = actions.ShouldHaveSingleItem();

        // Act
        await workspace.ApplyCodeAction(action);

        // Assert
        var otherText = await workspace.GetDocumentText(other);
        var mainText = await workspace.GetDocumentText("Test0.cs");
        otherText.ShouldBe("using System;\npublic sealed class Fixed { }");
        mainText.ShouldBe("using System;\npublic sealed class Main { }");
    }

    [Fact]
    public async Task A_project_reference_lets_the_main_document_use_the_module()
    {
        // Arrange
        var workspace = CodeFixWorkspace.CreateWithProjectReference(
            "public sealed class Primary { public Module Module { get; } = new(); }",
            "public sealed class Module { }",
            "Sample.Module",
            new CodeFixWorkspaceOptions { AssemblyName = "Sample.Primary" });

        // Act
        var diagnostics = await workspace.GetCompilationDiagnostics();

        // Assert
        diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        workspace.Project.AssemblyName.ShouldBe("Sample.Primary");
        workspace.Document.Name.ShouldBe("Primary.cs");
    }

    [Fact]
    public async Task A_marker_that_the_document_lacks_is_reported()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("public sealed class Sample { }");

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await workspace.CreateDocumentDiagnostic(ReplacingCodeFix.Id, "Missing"));

        // Assert
        exception.Message.ShouldBe("Could not find marker text 'Missing' in document 'Test0.cs'.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_project_references_the_test_framework_unless_a_test_leaves_it_out(bool referenced)
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create(
            "public sealed class Sample { [Xunit.Fact] public void Runs() { } }",
            new CodeFixWorkspaceOptions { ReferencesTestFramework = referenced });

        // Act
        var diagnostics = await workspace.GetCompilationDiagnostics();

        // Assert
        diagnostics.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBe(!referenced);
    }

    [Fact]
    public void A_compilation_can_drop_the_test_framework()
    {
        // Arrange
        var compilation = AnalyzerTestHarness.CreateCompilation("public sealed class Sample { }", defaultUsings: string.Empty);

        // Act
        var production = compilation.WithoutTestFramework();

        // Assert
        compilation.GetTypeByMetadataName("Xunit.FactAttribute").ShouldNotBeNull();
        production.GetTypeByMetadataName("Xunit.FactAttribute").ShouldBeNull();
        production.GetTypeByMetadataName("System.Object").ShouldNotBeNull();
    }
}
