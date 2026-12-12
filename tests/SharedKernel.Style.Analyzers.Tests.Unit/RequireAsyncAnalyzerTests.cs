using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for the SKSTYLE021 rule that requires an async function to await a task it gets from another call.</summary>
public sealed class RequireAsyncAnalyzerTests
{
    [Theory]
    [InlineData("Task<int> M() => Inner();")]
    [InlineData("Task M() { return Inner(); }")]
    [InlineData("ValueTask M() => RunValue();")]
    [InlineData("ValueTask<int> M() { return InnerValue(); }")]
    [InlineData("Task M() => Task.WhenAll(Inner(), Inner());")]
    [InlineData("Task M() => Task.Run(() => { });")]
    [InlineData("Task M() => Task.Delay(1);")]
    [InlineData("Task<int> M() => (Inner())!;")]
    [InlineData("Task M() => (Task)Inner();")]
    [InlineData("Task? M(C? other) => other?.Run();")]
    [InlineData("public override Task<int> Load() => Inner();")]
    [InlineData("Task<int> IContract.Load() => Inner();")]
    [InlineData("static Task Main() => Inner();")]
    public async Task Returning_a_task_from_another_call_is_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData("Task M(bool flag) => flag ? Task.CompletedTask : Inner();")]
    [InlineData("Task<int> M(int key) => key switch { 0 => Task.FromResult(0), _ => Inner() };")]
    [InlineData("Task<int> M(Task<int>? cached) => cached ?? Inner();")]
    [InlineData("Task<int> M(bool flag) { if (flag) { return Task.FromResult(0); } return Inner(); }")]
    [InlineData("ValueTask<int> M() => new ValueTask<int>(Inner());")]
    [InlineData("ValueTask<int> M() => new(Inner());")]
    [InlineData("Task<int> M() { var task = Inner(); return task; }")]
    [InlineData("Task<int> M() { Task<int> task; task = Inner(); return task; }")]
    [InlineData("Task<int> M() { var first = Inner(); var second = first; return second; }")]
    public async Task One_pending_return_among_completed_or_stored_tasks_is_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldHaveSingleItem().GetMessage(System.Globalization.CultureInfo.InvariantCulture)
            .ShouldBe("Method 'M' returns a task from another call without awaiting it; declare it async and await the task");
    }

    [Theory]
    [InlineData("Task M() { return Local(); Task Local() => Inner(); }", "Local function 'Local'")]
    [InlineData("void M() { Task<int> Local() { return Inner(); } }", "Local function 'Local'")]
    [InlineData("void M() { Func<Task<int>> load = () => { return Inner(); }; }", "The lambda")]
    [InlineData("void M() { Func<int, Task<int>> load = static key => { return Inner(); }; }", "The lambda")]
    [InlineData("void M() { Func<Task<int>> load = delegate { return Inner(); }; }", "The anonymous method")]
    [InlineData("void M() { Use(() => { return Inner(); }); } static void Use(Func<Task<int>> load) { }", "The lambda")]
    public async Task Local_functions_block_lambdas_and_anonymous_methods_are_reported(string member, string subject)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.Select(static diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture))
            .ShouldContain(message => message.StartsWith(subject, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("void M() { Func<Task<int>> load = () => Inner(); }")]
    [InlineData("void M() { Func<int, Task<int>> load = static key => Inner(); }")]
    [InlineData("void M() { var load = () => Inner(); }")]
    [InlineData("void M() { Use(() => Inner()); } static void Use(Func<Task<int>> load) { }")]
    public async Task Expression_lambdas_are_reported_only_when_the_option_includes_them(string member)
    {
        // Act
        var unset = await RequireAsyncScenario.Analyze(member);
        var excluded = await RequireAsyncScenario.Analyze(member, expressionLambdas: "false");
        var invalid = await RequireAsyncScenario.Analyze(member, expressionLambdas: "yes");
        var included = await RequireAsyncScenario.Analyze(member, expressionLambdas: "true");

        // Assert
        unset.ShouldBeEmpty();
        excluded.ShouldBeEmpty();
        invalid.ShouldBeEmpty();
        included.ShouldHaveSingleItem().GetMessage(System.Globalization.CultureInfo.InvariantCulture)
            .ShouldStartWith("The lambda returns a task from another call", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("async Task<int> M() => await Inner();")]
    [InlineData("Task M() => Task.CompletedTask;")]
    [InlineData("Task<int> M() => Task.FromResult(1);")]
    [InlineData("Task M() => Task.FromException(new InvalidOperationException());")]
    [InlineData("Task<int> M() => Task.FromCanceled<int>(new CancellationToken(true));")]
    [InlineData("ValueTask M() => ValueTask.CompletedTask;")]
    [InlineData("ValueTask<int> M() => ValueTask.FromResult(1);")]
    [InlineData("ValueTask<int> M() => ValueTask.FromException<int>(new InvalidOperationException());")]
    [InlineData("ValueTask M() => ValueTask.FromCanceled(new CancellationToken(true));")]
    [InlineData("ValueTask M() => default;")]
    [InlineData("ValueTask<int> M() => default(ValueTask<int>);")]
    [InlineData("ValueTask M() => new ValueTask();")]
    [InlineData("ValueTask<int> M() => new ValueTask<int>(1);")]
    [InlineData("ValueTask<int> M() => new(1);")]
    [InlineData("Task<int> M(bool flag) { if (flag) { return Task.FromResult(0); } return Task.FromResult(1); }")]
    [InlineData("Task<int> M(bool flag) => flag ? Task.FromResult(0) : throw new InvalidOperationException();")]
    public async Task Synchronous_functions_that_return_only_completed_tasks_are_not_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Task<int> M() => _stored;")]
    [InlineData("Task<int> M() => Stored;")]
    [InlineData("Task<int> M() => this._stored;")]
    [InlineData("Task<int> M() => _source.Task;")]
    [InlineData("Task<int> M(Task<int> task) => task;")]
    [InlineData("Task<int> M(Task<int>[] tasks) => tasks[0];")]
    [InlineData("Task<int> M() { var task = _stored; return task; }")]
    [InlineData("ValueTask<int> M() => new ValueTask<int>(_stored);")]
    [InlineData("Task M() => new Task(() => { });")]
    [InlineData("Task<int> M() => throw new NotSupportedException();")]
    [InlineData("Task<int> M() { throw new NotSupportedException(); }")]
    [InlineData("Task<int>? M() => null;")]
    public async Task Stored_tasks_and_throwing_functions_are_not_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Task<int> M(ref int value) => Inner();")]
    [InlineData("Task<int> M(out int value) { value = 0; return Inner(); }")]
    [InlineData("Task<int> M(in int value) => Inner();")]
    [InlineData("Task<int> M(ReadOnlySpan<char> text) => Inner();")]
    [InlineData("unsafe Task<int> M(int* pointer) => Inner();")]
    [InlineData("unsafe Task<int> M() => Inner();")]
    [InlineData("Task<int> M() { unsafe { return Inner(); } }")]
    [InlineData("[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)] Task<int> M() => Inner();")]
    [InlineData("Task<int> M() { lock (_gate) { return Inner(); } }")]
    [InlineData("Task<int> M(bool flag) { lock (_gate) { if (flag) { return Task.FromResult(1); } } return Inner(); }")]
    public async Task Functions_that_cannot_be_async_or_await_are_not_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("void M() { System.Linq.Expressions.Expression<Func<Task<int>>> tree = () => Inner(); }")]
    [InlineData("void M() { var tasks = System.Linq.Enumerable.Select(new[] { 1 }, key => Inner()); }")]
    [InlineData("void M() { var lazy = new Lazy<Task<int>>(() => Inner()); }")]
    [InlineData("void M() { Func<Task<int>> load = async () => await Inner(); }")]
    [InlineData("Task M() { Func<Task<int>> load = async () => await Inner(); return Task.CompletedTask; }")]
    [InlineData("IAsyncEnumerable<int> M() => Stream();")]
    [InlineData("System.Runtime.CompilerServices.ConfiguredTaskAwaitable<int> M() => Inner().ConfigureAwait(false);")]
    [InlineData("Task<int> Property => Inner();")]
    public async Task Projections_expression_trees_and_other_return_types_are_not_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member, expressionLambdas: "true");

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public abstract class Shape { public abstract Task<int> Load(); }")]
    [InlineData("public interface IShape { Task<int> Load(); }")]
    [InlineData("public partial class Shape { partial void Hook(); public partial Task<int> Load(); public partial Task<int> Load() => Task.FromResult(1); }")]
    [InlineData("public class Shape { [System.Runtime.InteropServices.DllImport(\"native\")] public static extern Task<int> Load(); }")]
    [InlineData("public ref struct Shape { public Task<int> Load() => Task.Run(() => 1); }")]
    [InlineData("namespace Custom { public class Task { } public class Shape { Task Create() => new Task(); Task Load() => Create(); } }")]
    public async Task Members_without_bodies_ref_structs_and_unrelated_task_types_are_not_reported(string source)
    {
        // Arrange
        var compilation = AnalyzerTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = await AnalyzerRun.GetDiagnostics(compilation, new RequireAsyncAnalyzer(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Task<int> M() => Value<Task<int>>(); static T Value<T>() => default!;")]
    [InlineData("Task<int> M() { return Value<Task<int>>(); } static T Value<T>() => default!;")]
    [InlineData("Task M() { using (ExecutionContext.SuppressFlow()) { return Task.Run(() => { }); } }")]
    [InlineData("Task M() { using var flow = ExecutionContext.SuppressFlow(); return Task.Run(() => { }); }")]
    public async Task Generic_values_and_returns_under_suppressed_execution_flow_are_not_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Task<int> M() => Load<int>(); static Task<T> Load<T>() => Task.FromResult(default(T)!);")]
    [InlineData("Task<int> M(Func<Task<int>> load) => load();")]
    [InlineData("Task M() { using (new MemoryStream()) { return Run(); } }")]
    [InlineData("Task M() { using var stream = new MemoryStream(); return Run(); }")]
    public async Task Generic_task_factories_delegate_calls_and_other_using_scopes_are_still_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_stream_that_passes_the_array_overloads_to_the_same_overloads_is_not_reported()
    {
        // Arrange
        var compilation = AnalyzerTestHarness.CreateCompilation(RequireAsyncStreamSource.Wrapper(
            "_inner.ReadAsync(buffer, offset, count, cancellationToken)",
            "_inner.WriteAsync(buffer, offset, count, cancellationToken)"));

        // Act
        var diagnostics = await AnalyzerRun.GetDiagnostics(compilation, new RequireAsyncAnalyzer(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stream_whose_array_overloads_return_another_call_is_reported()
    {
        // Arrange
        var compilation = AnalyzerTestHarness.CreateCompilation(RequireAsyncStreamSource.Wrapper(
            "Task.FromResult(0).ContinueWith(static task => task.Result, cancellationToken)",
            "_inner.FlushAsync(cancellationToken)"));

        // Act
        var diagnostics = await AnalyzerRun.GetDiagnostics(compilation, new RequireAsyncAnalyzer(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        diagnostics.Length.ShouldBe(2, "only a call to the same array overload keeps the overload the caller chose");
    }

    [Theory]
    [InlineData("TestSource.cs", 1)]
    [InlineData("TestSource.g.cs", 0)]
    public async Task Generated_code_is_not_analyzed(string path, int expected)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze("Task<int> M() => Inner();", path);

        // Assert
        diagnostics.Length.ShouldBe(expected);
    }

    [Fact]
    public async Task Diagnostic_points_at_the_function_name_or_lambda_arrow()
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze("Task<int> M() { Func<Task<int>> load = () => Inner(); return load(); }", expressionLambdas: "true");

        // Assert
        diagnostics.Select(static diagnostic => diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan))
            .OrderBy(static text => text, StringComparer.Ordinal)
            .ToArray()
            .ShouldBe(["=>", "M"]);
    }

    [Theory]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE021", "Callers rely on the synchronous argument check.")] Task<int> M() => Inner();""")]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("skstyle021", "Callers rely on the synchronous argument check.")] Task<int> M() => Inner();""")]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE021", "Callers rely on the synchronous argument check.")] Task<int> M() { return Local(); Task<int> Local() => Inner(); }""")]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE021", "Callers rely on the synchronous argument check.")] void M() { Func<Task<int>> load = () => { return Inner(); }; }""")]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE021", "The double throws synchronously like the real store.")] private sealed class Double { Task<int> M() => Inner(); }""")]
    public async Task A_function_exempted_from_the_rule_with_a_reason_is_not_reported(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE009", "Callers rely on the synchronous argument check.")] Task<int> M() => Inner();""")]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE021", " ")] Task<int> M() => Inner();""")]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE021", "Callers rely on the synchronous argument check.")] void Other() { } Task<int> M() => Inner();""")]
    public async Task An_exemption_from_another_rule_without_a_reason_or_on_another_member_does_not_hide_the_diagnostic(string member)
    {
        // Act
        var diagnostics = await RequireAsyncScenario.Analyze(member);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public void Analyzer_rejects_a_null_context()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Action)(() => new RequireAsyncAnalyzer().Initialize(null!)));

        // Assert
        exception.ParamName.ShouldBe("context");
    }
}
