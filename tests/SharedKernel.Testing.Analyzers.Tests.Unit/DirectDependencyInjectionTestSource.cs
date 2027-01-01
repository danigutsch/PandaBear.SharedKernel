using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Builds analyzer fixtures using the real dependency injection reference types.</summary>
internal static class DirectDependencyInjectionTestSource
{
    /// <summary>Diagnostic ID for the direct dependency injection rule.</summary>
    public const string DiagnosticId = "SKTEST023";

    /// <summary>Compiles test members with the requested diagnostic severity and source path.</summary>
    public static CSharpCompilation Compile(string members, ReportDiagnostic? severity = ReportDiagnostic.Warn, string path = "TestSource.cs")
    {
        var compilation = AnalyzerTestHarness.CreateCompilation($$"""
            using Microsoft.Extensions.DependencyInjection;
            using Collection = Microsoft.Extensions.DependencyInjection.ServiceCollection;
            using TestCase = Xunit.FactAttribute;

            public sealed class Tests
            {
                private readonly IServiceCollection services = null!;
                private readonly IServiceProvider provider = null!;
                private readonly ServiceProvider concreteProvider = null!;
                private readonly IServiceScopeFactory scopeFactory = null!;
                private readonly IKeyedServiceProvider keyedProvider = null!;

                {{members}}
            }
            """, path: path);
        return severity is { } level
            ? compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
                compilation.Options.SpecificDiagnosticOptions.SetItem(DiagnosticId, level)))
            : compilation;
    }

    /// <summary>Compiles test members against a separate library that extends the container and its builder.</summary>
    public static CSharpCompilation CompileWithTourLibrary(string members)
    {
        var library = AnalyzerTestHarness.CreateCompilation("""
            using Microsoft.Extensions.DependencyInjection;

            public interface ITourBuilder
            {
                IServiceCollection Services { get; }
            }

            public static class TourExtensions
            {
                public static IServiceCollection AddTours(this IServiceCollection services) => services;
                public static ITourBuilder WithPrices(this ITourBuilder builder) => builder;
                public static IServiceProvider StartTours(this IServiceProvider provider) => provider;
                public static string Describe(this string name, IServiceCollection services) => name + services.Count;
            }
            """, path: "TourExtensions.cs").WithAssemblyName("TourLibrary");
        var tests = Compile(members);
        var own = CSharpSyntaxTree.ParseText("""
            using Microsoft.Extensions.DependencyInjection;

            internal static class OwnTours
            {
                public static IServiceCollection AddOwnTours(this IServiceCollection services) => services;
            }
            """, (CSharpParseOptions)tests.SyntaxTrees[0].Options, "OwnTours.cs", cancellationToken: TestContext.Current.CancellationToken);
        var compilation = tests.AddReferences(library.ToMetadataReference()).AddSyntaxTrees(own);
        compilation.GetDiagnostics(TestContext.Current.CancellationToken).ShouldNotContain(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        return compilation;
    }
}
