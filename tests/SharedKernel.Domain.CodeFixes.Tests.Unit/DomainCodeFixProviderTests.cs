using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using SharedKernel.Testing.Roslyn;
using SharedKernel.Domain.Analyzers;

namespace SharedKernel.Domain.CodeFixes.Tests.Unit;

/// <summary>Tests the code fix provider that makes non-private domain property setters private.</summary>
public sealed class DomainCodeFixProviderTests
{
    [Theory]
    [InlineData("public int Count { get; set; }", "set;")]
    [InlineData("public int Count { get; internal set; }", "internal set;")]
    [InlineData("public int Count { get; protected internal set; }", "protected internal set;")]
    public async Task Setter_fix_makes_the_setter_private(string propertyDeclaration, string marker)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public sealed class Tour
            {
                {{propertyDeclaration}}
            }
            """;
        var workspace = CodeFixWorkspace.Create(source);
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.NonPrivateSetter, marker);

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);
        var codeAction = offeredActions.ShouldHaveSingleItem();
        await workspace.ApplyCodeAction(codeAction);
        var updatedText = await workspace.GetDocumentText();
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        var compilationErrors = compilationDiagnostics.Where(static candidate => candidate.Severity == DiagnosticSeverity.Error).ToArray();

        // Assert
        codeAction.EquivalenceKey.ShouldBe("MakeDomainSetterPrivate");
        updatedText.ShouldContain("public int Count { get; private set; }", StringComparison.Ordinal);
        compilationErrors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Writes_inside_the_declaring_type_keep_the_fix_available()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed partial class Tour
            {
                public int Count { get; set; }

                public void Increment() => Count++;

                public void Reset()
                {
                    this.Count = 0;
                }

                private sealed class Snapshot
                {
                    public static void Restore(Tour tour) => tour.Count = 1;
                }
            }
            """;
        var workspace = CodeFixWorkspace.Create(source);
        workspace.AddDocument(
            """
            namespace Demo;

            public sealed partial class Tour
            {
                public void Double() => Count *= 2;
            }
            """,
            "TourPart.cs");
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.NonPrivateSetter, "set;");

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);
        var codeAction = offeredActions.ShouldHaveSingleItem();
        await workspace.ApplyCodeAction(codeAction);
        var updatedText = await workspace.GetDocumentText();
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        var compilationErrors = compilationDiagnostics.Where(static candidate => candidate.Severity == DiagnosticSeverity.Error).ToArray();

        // Assert
        updatedText.ShouldContain("public int Count { get; private set; }", StringComparison.Ordinal);
        compilationErrors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reads_outside_the_declaring_type_keep_the_fix_available()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Tour
            {
                public int Count { get; set; }
            }

            public static class Reader
            {
                public static int Read(Tour tour) => tour.Count;
            }
            """;
        var workspace = CodeFixWorkspace.Create(source);
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.NonPrivateSetter, "set;");

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);

        // Assert
        offeredActions.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("tour.Count = 1;")]
    [InlineData("(tour.Count) = 1;")]
    [InlineData("tour.Count += 1;")]
    [InlineData("tour.Count ??= 1;")]
    [InlineData("tour.Count++;")]
    [InlineData("--tour.Count;")]
    [InlineData("_ = new Tour { Count = 1 };")]
    [InlineData("_ = tour with { Count = 1 };")]
    [InlineData("(tour.Count, _) = (1, 2);")]
    [InlineData("((tour.Count, _), _) = ((1, 2), 3);")]
    [InlineData("tour?.Count = 1;")]
    public async Task Write_outside_the_declaring_type_offers_no_fix(string writeStatement)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public sealed record Tour
            {
                public int? Count { get; set; }
            }

            public static class Writer
            {
                public static void Write(Tour tour)
                {
                    {{writeStatement}}
                }
            }
            """;
        var workspace = CodeFixWorkspace.Create(source);
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.NonPrivateSetter, "set;");

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);

        // Assert
        offeredActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Write_in_another_document_offers_no_fix()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Tour
            {
                public int Count { get; set; }
            }
            """;
        var workspace = CodeFixWorkspace.Create(source);
        workspace.AddDocument(
            """
            namespace Demo;

            public static class Writer
            {
                public static void Write(Tour tour) => tour.Count = 1;
            }
            """,
            "Writer.cs");
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.NonPrivateSetter, "set;");

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);

        // Assert
        offeredActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public abstract class Tour { public abstract int Count { get; set; } }")]
    [InlineData("public class Tour { public virtual int Count { get; set; } }")]
    [InlineData("public sealed class Tour : Entity { public override int Count { get; set; } } public abstract class Entity { public abstract int Count { get; set; } }")]
    [InlineData("public sealed class Tour : ICounted { public int Count { get; set; } } public interface ICounted { int Count { get; set; } }")]
    [InlineData("public sealed class Tour : ICounted { int ICounted.Count { get; set; } } public interface ICounted { int Count { get; set; } }")]
    [InlineData("public interface ICounted { int Count { get; set; } }")]
    public async Task Setter_that_cannot_become_private_offers_no_fix(string declarations)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            {{declarations}}
            """;
        var workspace = CodeFixWorkspace.Create(source);
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.NonPrivateSetter, "set;");

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);

        // Assert
        offeredActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Diagnostic_outside_a_setter_offers_no_fix()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Tour
            {
                public int Count { get; set; }
            }
            """;
        var workspace = CodeFixWorkspace.Create(source);
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.NonPrivateSetter, "get;");

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);

        // Assert
        offeredActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("OrderFailures", "OrderFailuresErrors")]
    [InlineData("OrderError", "OrderErrors")]
    public async Task Error_class_fix_renames_the_class_and_its_references(string name, string expectedName)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public static class {{name}}
            {
                public static string NotFound() => "order.not_found";
            }

            public static class Reader
            {
                public static string Read() => {{name}}.NotFound();
            }
            """;
        var workspace = CodeFixWorkspace.Create(source);
        workspace.AddDocument(
            $$"""
            namespace Demo;

            public static class Writer
            {
                public static string Write() => {{name}}.NotFound();
            }
            """,
            "Writer.cs");
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.ErrorClassSuffix, name);

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);
        var codeAction = offeredActions.ShouldHaveSingleItem();
        await workspace.ApplyCodeAction(codeAction);
        var updatedText = await workspace.GetDocumentText();
        var updatedWriterText = await workspace.GetDocumentText("Writer.cs");
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        var compilationErrors = compilationDiagnostics.Where(static candidate => candidate.Severity == DiagnosticSeverity.Error).ToArray();

        // Assert
        codeAction.Title.ShouldBe($"Rename to '{expectedName}'");
        codeAction.EquivalenceKey.ShouldBe($"RenameErrorClass:{expectedName}");
        updatedText.ShouldContain($"public static class {expectedName}", StringComparison.Ordinal);
        updatedText.ShouldContain($"public static string Read() => {expectedName}.NotFound();", StringComparison.Ordinal);
        updatedWriterText.ShouldContain($"public static string Write() => {expectedName}.NotFound();", StringComparison.Ordinal);
        compilationErrors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public static class OrderFailures { } public static class OrderFailuresErrors { }", "OrderFailures")]
    [InlineData("public static class OrderRules { public static class Failures { } }", "Failures")]
    [InlineData("public enum OrderFailures { None }", "OrderFailures")]
    public async Task Error_class_fix_is_not_offered_when_the_rename_is_unsafe(string declarations, string marker)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            {{declarations}}
            """;
        var workspace = CodeFixWorkspace.Create(source);
        var provider = new DomainCodeFixProvider();
        var diagnostic = await workspace.CreateDocumentDiagnostic(DomainDiagnosticIds.ErrorClassSuffix, marker);

        // Act
        var offeredActions = await workspace.GetCodeActions(provider, diagnostic);

        // Assert
        offeredActions.ShouldBeEmpty();
    }

    [Fact]
    public void Provider_fixes_setter_and_error_class_diagnostics_and_batches_only_setter_fixes()
    {
        // Arrange
        var provider = new DomainCodeFixProvider();

        // Act
        var fixableDiagnosticIds = provider.FixableDiagnosticIds;
        var fixAllProvider = provider.GetFixAllProvider().ShouldNotBeNull();
        var fixAllDiagnosticIds = fixAllProvider.GetSupportedFixAllDiagnosticIds(provider).ToArray();
        var supportedScopes = fixAllProvider.GetSupportedFixAllScopes().ToArray();
        var batchScopes = WellKnownFixAllProviders.BatchFixer.GetSupportedFixAllScopes().ToArray();

        // Assert
        fixableDiagnosticIds.ShouldBe([DomainDiagnosticIds.NonPrivateSetter, DomainDiagnosticIds.ErrorClassSuffix]);
        fixAllDiagnosticIds.ShouldBe([DomainDiagnosticIds.NonPrivateSetter], "A rename changes every document that names the class, so renames are applied one at a time.");
        supportedScopes.ShouldBe(batchScopes, "Each setter fix is independent, so the batch fixer can merge them.");
    }
}
