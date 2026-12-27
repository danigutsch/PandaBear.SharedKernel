using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE036, which reports production code that blocks a thread on a task.</summary>
public sealed class BlockingWaitAnalyzerTests
{
    private const string DiagnosticId = "SKSTYLE036";

    [Theory]
    [InlineData("public int Run(Task<int> task) => task.Result;", "task.Result", "Task.Result")]
    [InlineData("public int Run(ValueTask<int> task) => task.Result;", "task.Result", "ValueTask.Result")]
    [InlineData("public void Run(Task task) => task.Wait();", "task.Wait()", "Task.Wait")]
    [InlineData("public void Run(Task task, CancellationToken ct) => task.Wait(ct);", "task.Wait(ct)", "Task.Wait")]
    [InlineData("public int Run(Task<int> task, Task<int> other) => other.IsCompletedSuccessfully ? task.Result : 0;", "task.Result", "Task.Result")]
    [InlineData("public int Run(Task<int> task) => task.IsCompletedSuccessfully ? 0 : task.Result;", "task.Result", "Task.Result")]
    [InlineData("public int Run(Task<int> task) => task.IsCompletedSuccessfully || task.Result > 0 ? 1 : 0;", "task.Result", "Task.Result")]
    [InlineData("public Task<int> Run(Task<int> task, Task<int> other) => task.ContinueWith(_ => other.Result, TaskScheduler.Default);", "other.Result", "Task.Result")]
    [InlineData("public void Run(Task a, Task b) => Task.WaitAll(a, b);", "Task.WaitAll(a, b)", "Task.WaitAll")]
    [InlineData("public int Run(Task a, Task b) => Task.WaitAny(a, b);", "Task.WaitAny(a, b)", "Task.WaitAny")]
    [InlineData("public void Run(Task task) => task.GetAwaiter().GetResult();", "task.GetAwaiter().GetResult()", "GetAwaiter().GetResult()")]
    [InlineData("public int Run(ValueTask<int> task) => task.GetAwaiter().GetResult();", "task.GetAwaiter().GetResult()", "GetAwaiter().GetResult()")]
    [InlineData("public int Run(Task<int> task) => task.ConfigureAwait(false).GetAwaiter().GetResult();", "task.ConfigureAwait(false).GetAwaiter().GetResult()", "GetAwaiter().GetResult()")]
    [InlineData("public Func<int> Run(Task<int> task) => () => task.Result;", "task.Result", "Task.Result")]
    [InlineData("public async Task<int> Run(Task<int> task) { await Task.Yield(); return task.Result; }", "task.Result", "Task.Result")]
    [InlineData("public int Run(Task<int> task) { if (task.IsCompleted) { return Read(); int Read() => task.Result; } return 0; }", "task.Result", "Task.Result")]
    [InlineData("public int Run(Task<int> task, bool wanted) => wanted ? task.Result : 0;", "task.Result", "Task.Result")]
    [InlineData("public int Run(Task<int> task, Task<int> other, bool wanted) => wanted && other.IsCompleted ? task.Result : 0;", "task.Result", "Task.Result")]
    [InlineData("public Func<Task<int>, int> Run() => done => done.Result;", "done.Result", "Task.Result")]
    [InlineData("public int Run(Task<int> task) => new Lazy<int>(() => task.Result).Value;", "task.Result", "Task.Result")]
    public async Task A_blocking_wait_on_a_task_is_reported(string member, string text, string name)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.Source(member), [], diagnosticId: DiagnosticId);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        DelayScenario.Text(diagnostic).ShouldBe(text);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe($"{name} blocks the thread until the task completes; await the task instead");
    }

    [Theory]
    [InlineData("public async Task<int> Run(Task<int> task) => await task;")]
    [InlineData("public string Run() => nameof(Task<int>.Result);")]
    [InlineData("public int Run(Own own) { own.Wait(); return own.Result + own.GetAwaiter().GetResult(); }")]
    [InlineData("public System.Runtime.CompilerServices.TaskAwaiter<int> Run(Task<int> task) => task.GetAwaiter();")]
    [InlineData("public Task Run(Task a, Task b) => Task.WhenAll(a, b);")]
    [InlineData("public bool Run(Task task) => task.IsCompleted;")]
    public async Task Awaits_and_members_of_other_types_are_not_reported(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.Source(member), [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public int Run(Task<int> task) => task.IsCompletedSuccessfully ? task.Result : 0;")]
    [InlineData("public int Run(Task<int> task) => task.IsCompleted ? task.GetAwaiter().GetResult() : 0;")]
    [InlineData("public int Run(Task<int> task) { if (task.IsCompletedSuccessfully) { return task.Result; } return 0; }")]
    [InlineData("public bool Run(Task<int> task) => !task.IsCompleted || (task.IsCompletedSuccessfully && task.Result > 0);")]
    [InlineData("public int Run(ValueTask<int> task) => task.IsCompletedSuccessfully ? task.Result : 0;")]
    [InlineData("public int Run(Task<int> task) => task.Wait(TimeSpan.FromSeconds(2)) ? task.Result : 0;")]
    [InlineData("public int Run(Task<int> task, bool wanted) => wanted && task.IsCompletedSuccessfully ? task.Result : 0;")]
    [InlineData("public int Run(Task<int> task, bool wanted) => task.IsCompletedSuccessfully && wanted ? task.Result : 0;")]
    [InlineData("public int Run(Task<int> task, bool wanted) { if (task.IsCompleted && wanted) { return task.GetAwaiter().GetResult(); } return 0; }")]
    [InlineData("public Task Run(Task<IDisposable> task) => task.ContinueWith(static done => done.Result.Dispose(), TaskScheduler.Default);")]
    public async Task The_result_of_a_task_that_has_completed_is_not_reported(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.Source(member), [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public bool Run(Task task) => task.Wait(100);")]
    [InlineData("public bool Run(Task task) => task.Wait(TimeSpan.FromSeconds(2));")]
    [InlineData("public bool Run(Task task, CancellationToken ct) => task.Wait(100, ct);")]
    [InlineData("public bool Run(Task a, Task b) => Task.WaitAll([a, b], 100);")]
    [InlineData("public int Run(Task a, Task b) => Task.WaitAny([a, b], TimeSpan.FromSeconds(2));")]
    public async Task A_wait_with_a_time_limit_is_not_reported(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.Source(member), [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE036", "The terminal raises this event on its own loop, which has no asynchronous form.")] public void Run(Task task) => task.Wait();""", 0)]
    [InlineData("""public void Run(Task task) { Block(); [SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE036", "The toolkit calls this function on its own loop, which has no asynchronous form.")] void Block() => task.Wait(); }""", 0)]
    [InlineData("""public void Run(Task task) { task.Wait(); Block(); [SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE036", "The toolkit calls this function on its own loop, which has no asynchronous form.")] void Block() => task.Wait(); }""", 1)]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE036", " ")] public void Run(Task task) => task.Wait();""", 1)]
    [InlineData("""[SharedKernel.CodeAnalysis.RuleExemption("SKSTYLE021", "Callers rely on the synchronous argument check.")] public void Run(Task task) => task.Wait();""", 1)]
    public async Task An_exemption_with_a_reason_is_honored(string member, int reported)
    {
        // Arrange
        var source = ProductionRuleScenario.Source(member) + """

            namespace SharedKernel.CodeAnalysis
            {
                [AttributeUsage(AttributeTargets.Method)]
                public sealed class RuleExemptionAttribute(string ruleId, string reason) : Attribute
                {
                    public string RuleId => ruleId;

                    public string Reason => reason;
                }
            }
            """;

        // Act
        var diagnostics = await DelayScenario.Analyze(source, [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.Length.ShouldBe(reported);
    }

    [Theory]
    [InlineData("return inner.ReadAsync(buffer, offset, count).GetAwaiter().GetResult();")]
    [InlineData("return inner.ReadAsync(buffer, offset, count).Result;")]
    [InlineData("var read = inner.ReadAsync(buffer, offset, count); read.Wait(); return 0;")]
    [InlineData("Func<int> read = () => inner.ReadAsync(buffer, offset, count).Result; return read();")]
    public async Task A_synchronous_member_that_a_base_type_of_another_assembly_requires_is_not_reported(string statement)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.StreamSource(statement), [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_synchronous_property_that_a_base_type_of_another_assembly_requires_is_not_reported()
    {
        // Arrange
        const string source = "public sealed class Sized(Task<long> size) : System.IO.MemoryStream { public override long Length => size.Result; }";

        // Act
        var diagnostics = await DelayScenario.Analyze(source, [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public sealed class Holder(Task<int> task) { private readonly int _value = task.Result; public int Value => _value; }")]
    [InlineData("public abstract class Sized { public abstract long Length { get; } } public sealed class Now(Task<long> size) : Sized { public override long Length => size.Result; }")]
    public async Task A_field_initializer_or_a_property_contract_of_the_same_assembly_is_reported(string source)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(source, [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("public sealed class Worker(Task task) : IDisposable { public void Dispose() => task.Wait(); }")]
    [InlineData("public sealed class Worker(Task task) : IDisposable { void IDisposable.Dispose() => task.GetAwaiter().GetResult(); }")]
    public async Task A_synchronous_member_that_an_interface_of_another_assembly_requires_is_not_reported(string source)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(source, [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public interface IJob { void Run(Task task); } public sealed class Job : IJob { public void Run(Task task) => task.Wait(); }")]
    [InlineData("public abstract class Job { public abstract void Run(Task task); } public sealed class Now : Job { public override void Run(Task task) => task.Wait(); }")]
    [InlineData("public sealed class Reader(System.IO.Stream inner) : System.IO.MemoryStream { public override Task FlushAsync(CancellationToken ct) { inner.FlushAsync(ct).Wait(ct); return Task.CompletedTask; } }")]
    public async Task A_contract_of_the_same_assembly_or_one_that_returns_a_task_is_reported(string source)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(source, [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Generated_code_is_not_reported()
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.Source("public void Run(Task task) => task.Wait();"), [], "Worker.g.cs", DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_compilation_that_references_xUnit_is_test_code_and_is_not_reported()
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(
            ProductionRuleScenario.Source("public void Run(Task task) => task.Wait();"),
            [typeof(FactAttribute).Assembly],
            diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void The_rule_is_an_enabled_warning_with_a_help_link()
    {
        // Act
        var descriptor = new StyleAnalyzer().SupportedDiagnostics.ShouldHaveSingleItem(static item => item.Id == DiagnosticId);

        // Assert
        descriptor.IsEnabledByDefault.ShouldBeTrue();
        descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Warning);
        descriptor.HelpLinkUri.ShouldEndWith("README.md#skstyle036", StringComparison.Ordinal);
    }
}
