extern alias styleanalyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using RequireAsyncAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.RequireAsyncAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests the SKSTYLE021 code fix that makes a function async and awaits the tasks it returns.</summary>
public sealed class AwaitReturnedTaskCodeFixTests
{
    private const string DiagnosticId = "SKSTYLE021";

    [Theory]
    [InlineData("Task<int> M() => Inner();", "async Task<int> M() => await Inner();")]
    [InlineData("public Task M() { return Run(); }", "public async Task M() { await Run(); }")]
    [InlineData("private static Task<int> M() { return Inner(); }", "private static async Task<int> M() { return await Inner(); }")]
    [InlineData("ValueTask<int> M() => InnerValue();", "async ValueTask<int> M() => await InnerValue();")]
    [InlineData("ValueTask M() => RunValue();", "async ValueTask M() => await RunValue();")]
    [InlineData("Task M() => Task.WhenAll(Run(), Run());", "async Task M() => await Task.WhenAll(Run(), Run());")]
    [InlineData("Task M() => Inner();", "async Task M() => await Inner();")]
    [InlineData("Task<int> M() => (Inner())!;", "async Task<int> M() => await Inner();")]
    [InlineData("Task M() => (Task)Inner();", "async Task M() => await ((Task)Inner());")]
    [InlineData("Task<int> M() { var task = Inner(); return task; }", "async Task<int> M() { var task = Inner(); return await task; }")]
    [InlineData("Task<int> IContract.Load() => Inner();", "async Task<int> IContract.Load() => await Inner();")]
    [InlineData("public partial Task<int> Part() => Inner();", "public async partial Task<int> Part() => await Inner();")]
    public async Task Fix_adds_async_and_awaits_the_returned_task(string member, string expected)
    {
        // Act
        var changed = await AwaitReturnedTaskScenario.Fix(member);

        // Assert
        changed.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Task<int> M(bool flag) => flag ? Task.FromResult(0) : Inner();", "async Task<int> M(bool flag) => flag ? 0 : await Inner();")]
    [InlineData("Task<int> M(bool flag) => flag ? Inner() : Other();", "async Task<int> M(bool flag) => await (flag ? Inner() : Other());")]
    [InlineData("Task M(bool flag) => flag ? Task.CompletedTask : Run();", "async Task M(bool flag) => await (flag ? Task.CompletedTask : Run());")]
    [InlineData("Task<int> M(Task<int>? cached) => cached ?? Inner();", "async Task<int> M(Task<int>? cached) => await (cached ?? Inner());")]
    [InlineData(
        "Task<int> M(int key) => key switch { 0 => Task.FromResult(0), 1 => throw new InvalidOperationException(), _ => Inner() };",
        "async Task<int> M(int key) => key switch { 0 => 0, 1 => throw new InvalidOperationException(), _ => await Inner() };")]
    [InlineData("Task<int> M(int key) => key switch { 0 => Other(), _ => Inner() };", "async Task<int> M(int key) => await (key switch { 0 => Other(), _ => Inner() });")]
    [InlineData("Task<int> M(bool a, bool b) => a ? Task.FromResult(b ? 1 : 2) : Inner();", "async Task<int> M(bool a, bool b) => a ? (b ? 1 : 2) : await Inner();")]
    [InlineData("Task<int> M(bool flag) => flag ? Task.FromException<int>(new InvalidOperationException()) : Inner();", "=> await (flag ? Task.FromException<int>(new InvalidOperationException()) : Inner());")]
    [InlineData("ValueTask<int> M() => new ValueTask<int>(Inner());", "async ValueTask<int> M() => await Inner();")]
    [InlineData("ValueTask<int> M() => new(Inner());", "async ValueTask<int> M() => await Inner();")]
    [InlineData("ValueTask<int> M(bool flag) => flag ? new ValueTask<int>(1) : InnerValue();", "async ValueTask<int> M(bool flag) => flag ? 1 : await InnerValue();")]
    [InlineData("ValueTask<int> M(bool flag) => flag ? default : InnerValue();", "async ValueTask<int> M(bool flag) => flag ? default : await InnerValue();")]
    [InlineData("ValueTask<int> M(bool flag) => flag ? default(ValueTask<int>) : InnerValue();", "async ValueTask<int> M(bool flag) => flag ? default : await InnerValue();")]
    [InlineData("ValueTask<int> M(bool flag) => flag ? ValueTask.FromResult(1) : InnerValue();", "async ValueTask<int> M(bool flag) => flag ? 1 : await InnerValue();")]
    [InlineData("ValueTask<int> M(bool flag) => flag ? InnerValue() : InnerValue();", "async ValueTask<int> M(bool flag) => flag ? await InnerValue() : await InnerValue();")]
    [InlineData("ValueTask<int> M(int key) => key switch { 0 => InnerValue(), _ => InnerValue() };", "async ValueTask<int> M(int key) => key switch { 0 => await InnerValue(), _ => await InnerValue() };")]
    [InlineData("Task<bool> M(bool flag) => flag ? Task.FromResult(false) : Check();", "async Task<bool> M(bool flag) => await (flag ? Task.FromResult(false) : Check());")]
    [InlineData("ValueTask<bool> M(bool flag) => flag ? ValueTask.FromResult(true) : CheckValue();", "async ValueTask<bool> M(bool flag) => flag ? await ValueTask.FromResult(true) : await CheckValue();")]
    [InlineData("Task<bool> M(int key) => key switch { 0 => Task.FromResult(true), 1 => throw new InvalidOperationException(), _ => Check() };", "=> key switch { 0 => await Task.FromResult(true), 1 => throw new InvalidOperationException(), _ => await Check() };")]
    [InlineData("Task<bool> M(bool flag) { if (flag) { return Task.FromResult(true); } return Check(); }", "{ if (flag) { return true; } return await Check(); }")]
    public async Task Fix_rewrites_conditional_switch_and_wrapped_tasks(string member, string expected)
    {
        // Act
        var changed = await AwaitReturnedTaskScenario.Fix(member);

        // Assert
        changed.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(
        "Task<int> M(bool flag) { if (flag) { return Task.FromResult(0); } return Inner(); }",
        "async Task<int> M(bool flag) { if (flag) { return 0; } return await Inner(); }")]
    [InlineData(
        "ValueTask<int> M(int key) { if (key == 0) { return new ValueTask<int>(1); } if (key == 1) { return default; } return InnerValue(); }",
        "async ValueTask<int> M(int key) { if (key == 0) { return 1; } if (key == 1) { return default; } return await InnerValue(); }")]
    [InlineData(
        "ValueTask M(int key) { if (key == 0) { return default; } if (key == 1) { return new ValueTask(); } return RunValue(); }",
        "async ValueTask M(int key) { if (key == 0) { return; } if (key == 1) { return; } await RunValue(); }")]
    [InlineData(
        "ValueTask M(bool flag) { if (flag) { return new ValueTask(Run()); } return new(Other()); }",
        "async ValueTask M(bool flag) { if (flag) { await Run(); return; } await Other(); }")]
    [InlineData(
        "Task M(bool flag) { if (flag) { return Run(); } else { return Other(); } }",
        "async Task M(bool flag) { if (flag) { await Run(); } else { await Other(); } }")]
    [InlineData(
        "Task M(bool flag) { if (flag) { return Run(); } Console.WriteLine(); return Task.CompletedTask; }",
        "async Task M(bool flag) { if (flag) { await Run(); return; } Console.WriteLine(); }")]
    [InlineData(
        "Task M(bool flag) { if (flag) return Run(); return Task.CompletedTask; }",
        "async Task M(bool flag) { if (flag) { await Run(); return; } }")]
    [InlineData(
        "Task M(bool flag) { if (flag) { return Task.FromException(new InvalidOperationException()); } return Run(); }",
        "async Task M(bool flag) { if (flag) { await Task.FromException(new InvalidOperationException()); return; } await Run(); }")]
    [InlineData(
        "Task M(int key) { switch (key) { case 0: return Run(); default: return Task.CompletedTask; } }",
        "async Task M(int key) { switch (key) { case 0: await Run(); return; default: return; } }")]
    [InlineData(
        "Task M() { try { return Run(); } catch (InvalidOperationException) { return Other(); } }",
        "async Task M() { try { await Run(); } catch (InvalidOperationException) { await Other(); } }")]
    [InlineData(
        "Task<int> M() { using var stream = new MemoryStream(); return Inner(); }",
        "async Task<int> M() { using var stream = new MemoryStream(); return await Inner(); }")]
    [InlineData(
        "Task M() { while (true) { return Run(); } }",
        "async Task M() { while (true) { await Run(); return; } }")]
    [InlineData(
        "Task M(bool flag) { if (flag) { return Task.CompletedTask; /* done */ } return Run(); }",
        "async Task M(bool flag) { if (flag) { return; /* done */ } await Run(); }")]
    public async Task Fix_rewrites_every_return_of_a_block_body(string member, string expected)
    {
        // Act
        var changed = await AwaitReturnedTaskScenario.Fix(member);

        // Assert
        changed.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("void M() { Func<Task<int>> load = delegate { return Inner(); }; }", "Func<Task<int>> load = async delegate { return await Inner(); };")]
    [InlineData("void M() { Func<Task> load = () => { return Run(); }; }", "Func<Task> load = async () => { await Run(); };")]
    [InlineData("void M() { Func<int, Task<int>> load = static key => { return Inner(); }; }", "Func<int, Task<int>> load = static async key => { return await Inner(); };")]
    [InlineData("Task M() { return Local(); Task Local() => Run(); }", "async Task Local() => await Run();")]
    [InlineData("void M() { _ = Local(); static Task<int> Local() { return Inner(); } }", "static async Task<int> Local() { return await Inner(); }")]
    public async Task Fix_covers_block_lambdas_anonymous_methods_and_local_functions(string member, string expected)
    {
        // Act
        var changed = await AwaitReturnedTaskScenario.Fix(member);

        // Assert
        changed.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("void M() { Func<Task<int>> load = () => Inner(); }", "=> Inner()", "Func<Task<int>> load = async () => await Inner();")]
    [InlineData("void M() { Func<int, Task<int>> load = static key => Inner(); }", "=> Inner()", "Func<int, Task<int>> load = static async key => await Inner();")]
    [InlineData("void M() { Func<int, Task> load = key => Run(); }", "=> Run()", "Func<int, Task> load = async key => await Run();")]
    [InlineData("void M() { Func<int, Task> load = (int key) => Run(); }", "=> Run()", "Func<int, Task> load = async (int key) => await Run();")]
    public async Task Fix_covers_expression_lambdas_reported_on_request(string member, string marker, string expected)
    {
        // Act
        var changed = await AwaitReturnedTaskScenario.Fix(member, marker: marker);

        // Assert
        changed.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_keeps_layout_comments_and_attributes()
    {
        // Act
        var changed = await AwaitReturnedTaskScenario.Fix("""
            /// <summary>Loads.</summary>
                [Obsolete("old")]
                Task M(bool flag)
                {
                    // guard
                    if (flag)
                    {
                        return Run(); // first
                    }

                    Console.WriteLine();

                    return Other(
                        1,
                        2); // last
                }
            """);

        // Assert
        changed.ShouldContain("""
                [Obsolete("old")]
                async Task M(bool flag)
                {
                    // guard
                    if (flag)
                    {
                        await Run();
                        return; // first
                    }

                    Console.WriteLine();

                    await Other(
                        1,
                        2); // last
                }
            """, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Task<int> M() => Inner();", "await Inner().ConfigureAwait(false);")]
    [InlineData("Task M(bool flag) => flag ? Task.CompletedTask : Run();", "await (flag ? Task.CompletedTask : Run()).ConfigureAwait(false);")]
    [InlineData("Task<int> M(bool flag) => flag ? Task.FromResult(0) : Inner();", "flag ? 0 : await Inner().ConfigureAwait(false);")]
    [InlineData("ValueTask<int> M() => new ValueTask<int>(Inner());", "await Inner().ConfigureAwait(false);")]
    [InlineData("Task M() => (Task)Inner();", "await ((Task)Inner()).ConfigureAwait(false);")]
    public async Task Fix_configures_the_await_where_ca2007_is_reported(string member, string expected)
    {
        // Act
        var changed = await AwaitReturnedTaskScenario.Fix(member, static workspace => AwaitReturnedTaskScenario.SetSeverity(workspace, ReportDiagnostic.Warn));

        // Assert
        changed.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[*.cs]\ndotnet_diagnostic.CA2007.severity = warning\n", ReportDiagnostic.Suppress, true)]
    [InlineData("[*.cs]\ndotnet_diagnostic.CA2007.severity = none\n", ReportDiagnostic.Warn, false)]
    [InlineData("is_global = true\ndotnet_diagnostic.CA2007.severity = error\n", null, true)]
    [InlineData("is_global = true\ndotnet_diagnostic.CA2007.severity = warning\n", ReportDiagnostic.Suppress, false)]
    [InlineData("is_global = true\ndotnet_diagnostic.CA2007.severity = none\n", null, false)]
    [InlineData("[*.cs]\nindent_size = 4\n", ReportDiagnostic.Suppress, false)]
    [InlineData("[*.cs]\nindent_size = 4\n", null, false)]
    public async Task Fix_follows_the_ca2007_severity_of_the_file_before_the_project(string analyzerConfig, ReportDiagnostic? projectSeverity, bool configured)
    {
        // Act
        var changed = await AwaitReturnedTaskScenario.Fix("Task<int> M() => Inner();", workspace =>
        {
            if (projectSeverity is { } severity)
            {
                AwaitReturnedTaskScenario.SetSeverity(workspace, severity);
            }

            AwaitReturnedTaskScenario.AddAnalyzerConfig(workspace, analyzerConfig);
        });

        // Assert
        changed.ShouldContain(configured ? "=> await Inner().ConfigureAwait(false);" : "=> await Inner();", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Task<int>? M(bool flag) { if (flag) { return null; } return Inner(); }")]
    [InlineData("Task<int>? M(bool flag) => flag ? null : Inner();")]
    [InlineData("Task<int>? M(bool flag) { if (flag) { return default; } return Inner(); }")]
    [InlineData("Task? M(bool flag) { if (flag) { return default(Task); } return Run(); }")]
    [InlineData("ValueTask<int> M(bool flag, System.Threading.Tasks.Sources.IValueTaskSource<int> source) { if (flag) { return new(source, 0); } return InnerValue(); }")]
    [InlineData("ValueTask M(bool flag) => flag ? ValueTask.CompletedTask : RunValue();")]
    [InlineData("ValueTask M(bool flag) { return flag ? RunValue() : RunValue(); }")]
    [InlineData("ValueTask M(int key) => key switch { 0 => default, _ => RunValue() };")]
    public async Task Fix_is_not_offered_when_a_return_cannot_be_awaited(string member)
    {
        // Arrange
        var workspace = AwaitReturnedTaskScenario.Create(member);
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new RequireAsyncAnalyzer());
        var diagnostic = diagnostics.ShouldHaveSingleItem();

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);

        // Assert
        actions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Task<int> M() => Task.FromResult(1);", "M")]
    [InlineData("async Task<int> M() => await Inner();", "M")]
    [InlineData("int M() => 1;", "M")]
    [InlineData("int M() => 1;", "public partial class C")]
    public async Task Stale_diagnostic_offers_no_fix(string member, string marker)
    {
        // Arrange
        var workspace = AwaitReturnedTaskScenario.Create(member);
        var diagnostic = await workspace.CreateDocumentDiagnostic(DiagnosticId, marker);

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);

        // Assert
        actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Fix_all_rewrites_every_function_in_the_document()
    {
        // Arrange
        var workspace = AwaitReturnedTaskScenario.Create("""
            Task<int> M() => Inner();
                Task N(bool flag) { if (flag) { return Run(); } return Task.CompletedTask; }
                void Lambdas() { Func<Task<int>> load = () => { return Inner(); }; }
            """);
        var provider = new StyleCodeFixProvider();
        var analyzerDiagnostics = await workspace.GetAnalyzerDiagnostics(new RequireAsyncAnalyzer());
        var diagnostics = analyzerDiagnostics.ToArray();
        diagnostics.Length.ShouldBe(3);
        var actions = await workspace.GetCodeActions(provider, diagnostics[0]);

        // Act
        var context = new FixAllContext(workspace.Document, provider, FixAllScope.Document,
            actions.ShouldHaveSingleItem().EquivalenceKey, [DiagnosticId], new ResultProjectionFixAllDiagnostics(diagnostics),
            TestContext.Current.CancellationToken);
        var fix = await provider.GetFixAllProvider().GetFixAsync(context);
        await workspace.ApplyCodeAction(fix.ShouldNotBeNull());

        // Assert
        var changed = await workspace.GetDocumentText();
        changed.ShouldContain("async Task<int> M() => await Inner();", StringComparison.Ordinal);
        changed.ShouldContain("async Task N(bool flag) { if (flag) { await Run(); return; } }", StringComparison.Ordinal);
        changed.ShouldContain("Func<Task<int>> load = async () => { return await Inner(); };", StringComparison.Ordinal);
        var remaining = await workspace.GetAnalyzerDiagnostics(new RequireAsyncAnalyzer());
        remaining.ShouldBeEmpty();
        var compilerDiagnostics = await workspace.GetCompilationDiagnostics();
        compilerDiagnostics.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning).ShouldBeEmpty();
    }
}
