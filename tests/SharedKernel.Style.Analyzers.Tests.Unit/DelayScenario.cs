using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Runs the style analyzer over production or test code and keeps the diagnostics of one rule, SKSTYLE028 by default.</summary>
internal static class DelayScenario
{
    private const string DelayDiagnosticId = "SKSTYLE028";

    // The test host loads xUnit, so its trusted platform assemblies would make every compilation test code.
    private static readonly Lazy<MetadataReference[]> PlatformReferences = new(static () =>
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES").ShouldNotBeNull()).Split(Path.PathSeparator)
            .Where(static path => !Path.GetFileName(path).StartsWith("xunit", StringComparison.OrdinalIgnoreCase))
            .Select(static path => MetadataReference.CreateFromFile(path))]);

    // A reference keeps the metadata of its file in native memory, so each file gets one for the life of the test host.
    private static readonly ConcurrentDictionary<string, MetadataReference> FileReferences = new(StringComparer.Ordinal);

    private const string Usings = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;

        """;

    /// <summary>Compiles the member in a class of a production compilation, which references no test framework.</summary>
    /// <param name="member">The member under test.</param>
    /// <param name="path">The file path given to the syntax tree.</param>
    /// <param name="diagnosticId">The rule to keep.</param>
    public static async Task<ImmutableArray<Diagnostic>> Production(string member, string path = "TestSource.cs", string diagnosticId = DelayDiagnosticId) =>
        await Analyze(Source(member), [], path, diagnosticId);

    /// <summary>Compiles the source in a compilation that references the given test framework assemblies.</summary>
    /// <param name="source">The C# source, which gets the default usings.</param>
    /// <param name="references">The assemblies the compilation references besides the platform.</param>
    /// <param name="path">The file path given to the syntax tree.</param>
    /// <param name="diagnosticId">The rule to keep.</param>
    public static async Task<ImmutableArray<Diagnostic>> Analyze(string source, IEnumerable<Assembly> references, string path = "TestSource.cs", string diagnosticId = DelayDiagnosticId)
    {
        var tree = CSharpSyntaxTree.ParseText(Usings + source, new CSharpParseOptions(LanguageVersion.Preview), path: path);
        var compilation = CSharpCompilation.Create(
            "SharedKernel.Style.Analyzers.Tests.Unit.Delay",
            [tree],
            [.. PlatformReferences.Value, .. references.Select(static assembly => FileReferences.GetOrAdd(assembly.Location, static path => MetadataReference.CreateFromFile(path)))],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        ScenarioCompilation.ThrowIfBroken(compilation, TestContext.Current.CancellationToken);
        var diagnostics = await AnalyzerRun.GetDiagnostics(compilation, new StyleAnalyzer(), cancellationToken: TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(diagnostic => diagnostic.Id == diagnosticId)];
    }

    /// <summary>Returns a class that holds the member and a provider and token to pass.</summary>
    /// <param name="member">The member under test.</param>
    public static string Source(string member) => $$"""
        public sealed class Worker(TimeProvider time)
        {
            private readonly TimeProvider _time = time;

            public TimeProvider Time => _time;

            {{member}}
        }
        """;

    /// <summary>Returns the source text a diagnostic points at.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    public static string Text(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree.ShouldNotBeNull().GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan);
}
