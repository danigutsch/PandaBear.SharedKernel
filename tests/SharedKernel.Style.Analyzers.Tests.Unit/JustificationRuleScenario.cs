using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Runs the style analyzer over source for the justification and dynamic rules (SKSTYLE023 to SKSTYLE027) and keeps one rule's diagnostics.</summary>
internal static class JustificationRuleScenario
{
    /// <summary>Compiles the source, fails on compile errors, and returns the diagnostics of <paramref name="diagnosticId"/>.</summary>
    /// <param name="diagnosticId">The rule to keep.</param>
    /// <param name="source">The C# source, which gets the default usings.</param>
    /// <param name="options">The <c>.editorconfig</c> options, or null for none.</param>
    /// <param name="path">The file path given to the syntax tree.</param>
    public static async Task<ImmutableArray<Diagnostic>> Analyze(
        string diagnosticId,
        string source,
        ImmutableDictionary<string, string>? options = null,
        string path = "TestSource.cs")
    {
        var compilation = AnalyzerTestHarness.CreateCompilation(source, path: path);
        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();
        var diagnostics = await AnalyzerRun.GetDiagnostics(
            compilation, new StyleAnalyzer(), AnalyzerConfigTextOptionsProvider.ForEveryFile(options), TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(diagnostic => diagnostic.Id == diagnosticId)];
    }

    /// <summary>Returns the source text a diagnostic points at.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    public static string Text(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree.ShouldNotBeNull().GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan);

    /// <summary>Returns one <c>.editorconfig</c> option.</summary>
    /// <param name="key">The option key.</param>
    /// <param name="value">The option value.</param>
    public static ImmutableDictionary<string, string> Option(string key, string value) =>
        ImmutableDictionary<string, string>.Empty.Add(key, value);

    /// <summary>Returns a method whose try statement ends with the catch clause.</summary>
    /// <param name="catchClause">The catch clause under test.</param>
    public static string EmptyCatchSource(string catchClause) => $$"""
        public static class Cleanup
        {
            public static void Run(string path)
            {
                try
                {
                    File.Delete(path);
                }
                {{catchClause}}
            }
        }
        """;

    /// <summary>Returns a method that carries the attribute, with a constants class and a suppression alias in scope.</summary>
    /// <param name="attribute">The attribute under test, with brackets.</param>
    public static string SuppressionSource(string attribute) => $$"""
        using System.Diagnostics.CodeAnalysis;
        using Suppress = System.Diagnostics.CodeAnalysis.SuppressMessageAttribute;

        public static class Reasons
        {
            public const string Pending = "<Pending>";
            public const string Boundary = "The host logs every exception before it reaches this boundary.";
        }

        public static class Cleanup
        {
            {{attribute}}
            public static void Run() { }
        }
        """;

    /// <summary>Returns a type whose one member follows <paramref name="directive"/> and a bare restore.</summary>
    /// <param name="directive">The pragma directive under test.</param>
    public static string PragmaRestored(string directive) => PragmaType($"{directive}\n        public int Value() => 1;\n#pragma warning restore\n");

    /// <summary>Returns a type that holds the given members and directives.</summary>
    /// <param name="members">The members and directives.</param>
    public static string PragmaType(string members) => $$"""
        public sealed class Plugin
        {
        {{members}}
        }
        """;

    /// <summary>Returns a class that holds the member.</summary>
    /// <param name="member">The member under test.</param>
    public static string DynamicSource(string member) => $$"""
        public sealed class Consumer
        {
            {{member}}
        }
        """;
}
