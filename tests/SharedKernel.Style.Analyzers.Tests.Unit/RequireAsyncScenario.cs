using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Runs the SKSTYLE021 analyzer over one member placed in a class with task-returning helpers.</summary>
internal static class RequireAsyncScenario
{
    /// <summary>Compiles a class holding the member beside task-returning helpers and returns the SKSTYLE021 diagnostics.</summary>
    /// <param name="member">The member declaration under test.</param>
    /// <param name="path">The file path given to the syntax tree.</param>
    /// <param name="expressionLambdas">The value of <c>sharedkernel_style_require_async_expression_lambdas</c>, or null to leave it unset.</param>
    public static async Task<System.Collections.Immutable.ImmutableArray<Diagnostic>> Analyze(string member, string path = "TestSource.cs", string? expressionLambdas = null)
    {
        ArgumentNullException.ThrowIfNull(member);
        var compilation = AnalyzerTestHarness.CreateCompilation($$"""
            #nullable enable
            public interface IContract { Task<int> Load(); }
            public abstract class Base { public abstract Task<int> Load(); }
            public partial class C : Base, IContract
            {
                private readonly object _gate = new();
                private readonly Task<int> _stored = Task.FromResult(1);
                private readonly TaskCompletionSource<int> _source = new();
                private Task<int> Stored => _stored;
                private static async Task<int> Inner() { await Task.Yield(); return 1; }
                private static async ValueTask<int> InnerValue() { await Task.Yield(); return 1; }
                private static async IAsyncEnumerable<int> Stream() { await Task.Yield(); yield return 1; }
                private async Task Run() => await Task.Yield();
                private static async ValueTask RunValue() => await Task.Yield();
                {{(member.Contains("override", StringComparison.Ordinal) ? "" : "public override async Task<int> Load() => await Inner();")}}
                {{member}}
            }
            """, path: path);
        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Id != "CS0227");
        errors.ShouldBeEmpty();
        var options = expressionLambdas is null
            ? null
            : System.Collections.Immutable.ImmutableDictionary<string, string>.Empty.Add("sharedkernel_style_require_async_expression_lambdas", expressionLambdas);
        var diagnostics = await AnalyzerRun.GetDiagnostics(compilation, new RequireAsyncAnalyzer(), options, TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(static diagnostic => diagnostic.Id == "SKSTYLE021")];
    }
}
