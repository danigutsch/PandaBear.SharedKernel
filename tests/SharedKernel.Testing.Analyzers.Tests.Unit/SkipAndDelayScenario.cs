using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Compiles test source against xUnit's attributes and assertions and runs the testing analyzer for SKTEST025 and SKTEST026.</summary>
internal static class SkipAndDelayScenario
{
    private const string Usings = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Xunit;

        """;

    // Derived attributes from a referenced assembly, whose constructor bodies the analyzer cannot read.
    private const string LibrarySource = """
        namespace SkipLibrary;

        public static class LibraryConditions
        {
            public static bool HasDocker => false;
        }

        public sealed class LibraryDockerFactAttribute : FactAttribute
        {
            public LibraryDockerFactAttribute()
            {
                SkipType = typeof(LibraryConditions);
                SkipUnless = nameof(LibraryConditions.HasDocker);
                Skip = "Needs Docker";
            }
        }
        """;

    private static readonly Lazy<PortableExecutableReference> Library = new(CreateLibrary);

    /// <summary>Compiles the source, fails on compile errors, and returns the diagnostics of <paramref name="diagnosticId"/>.</summary>
    /// <param name="diagnosticId">The rule to keep.</param>
    /// <param name="source">The C# source, which gets the default usings.</param>
    /// <param name="referenceXunit">False compiles without xUnit, as a production project.</param>
    public static async Task<ImmutableArray<Diagnostic>> Analyze(string diagnosticId, string source, bool referenceXunit = true)
    {
        var compilation = Roslyn.AnalyzerTestHarness.CreateCompilation(
            source,
            referenceXunit ? Usings : Usings.Replace("using Xunit;", string.Empty, StringComparison.Ordinal),
            referenceXunit ? [typeof(FactAttribute).Assembly, typeof(Xunit.Assert).Assembly] : []);
        if (referenceXunit)
        {
            compilation = compilation.AddReferences(Library.Value);
        }
        else
        {
            // WHY: The test host's platform assemblies include xUnit, so a production project has to drop it explicitly.
            var xunit = compilation.References
                .Where(static reference => Path.GetFileName(reference.Display ?? string.Empty).StartsWith("xunit", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            compilation = compilation.RemoveReferences(xunit);
        }

        compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();
        var diagnostics = await AnalyzerRun.GetDiagnostics(compilation, new TestingAnalyzer(), cancellationToken: TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(diagnostic => diagnostic.Id == diagnosticId)];
    }

    /// <summary>Returns the source text a diagnostic points at.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    public static string Text(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree.ShouldNotBeNull().GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan);

    /// <summary>Returns a test class whose method carries the attributes, with skip conditions and derived fact attributes in scope.</summary>
    /// <param name="attributes">The attributes under test.</param>
    /// <param name="method">The test method declaration.</param>
    public static string SkipSource(string attributes, string method) => $$"""
        public static class Reasons
        {
            public const string Broken = "Broken";
        }

        public static class Conditions
        {
            public static bool HasDocker => false;
            public static bool IsWindows => OperatingSystem.IsWindows();
        }

        public sealed class DatabaseFactAttribute : FactAttribute;

        public sealed class DockerFactAttribute : FactAttribute
        {
            public DockerFactAttribute()
            {
                SkipType = typeof(Conditions);
                SkipUnless = nameof(Conditions.HasDocker);
                Skip = "Needs Docker";
            }
        }

        public sealed class Tests
        {
            {{attributes}}
            {{method}}

            private static void Run() { }
        }
        """;

    /// <summary>Returns an async test method that runs the statement with a token, a clock, and a duration in scope.</summary>
    /// <param name="statement">The statement under test.</param>
    /// <param name="attribute">The test attribute, or an empty string for a plain method.</param>
    public static string DelaySource(string statement, string attribute = "[Fact]") => $$"""
        public sealed class Waiter
        {
            public Task Delay(int milliseconds) => Task.CompletedTask;
        }

        public sealed class Tests
        {
            {{attribute}}
            public async Task Waits()
            {
                var ct = CancellationToken.None;
                var clock = TimeProvider.System;
                var milliseconds = 10;
                {{statement}}
            }
        }
        """;

    /// <summary>Returns a test class whose helper returns the data row expression, with an existing row and skip conditions in scope.</summary>
    /// <param name="row">The data row expression under test.</param>
    public static string DataRowSource(string row) => $$"""
        public static class Conditions
        {
            public static bool HasDocker => false;
            public static bool IsWindows => OperatingSystem.IsWindows();
        }

        public sealed class Tests
        {
            public static ITheoryDataRow Row(TheoryDataRow<int> existing) => {{row}};
        }
        """;

    private static PortableExecutableReference CreateLibrary()
    {
        var library = Roslyn.AnalyzerTestHarness.CreateCompilation(LibrarySource, Usings, [typeof(FactAttribute).Assembly], assemblyName: "SkipLibrary");
        using var image = new MemoryStream();
        var result = library.Emit(image);
        result.Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return MetadataReference.CreateFromImage(image.ToArray());
    }
}
