using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE028, which reports a delay in production code that no TimeProvider drives.</summary>
public sealed class DelayAnalyzerTests
{
    [Theory]
    [InlineData("public async Task Run() => await Task.Delay(100);", "Task.Delay(100)", "Task.Delay")]
    [InlineData("public async Task Run(CancellationToken ct) => await Task.Delay(100, ct);", "Task.Delay(100, ct)", "Task.Delay")]
    [InlineData("public async Task Run() => await Task.Delay(TimeSpan.FromSeconds(1));", "Task.Delay(TimeSpan.FromSeconds(1))", "Task.Delay")]
    [InlineData("public async Task Run(CancellationToken ct) => await Task.Delay(TimeSpan.FromSeconds(1), ct);", "Task.Delay(TimeSpan.FromSeconds(1), ct)", "Task.Delay")]
    [InlineData("public void Run() => Thread.Sleep(100);", "Thread.Sleep(100)", "Thread.Sleep")]
    [InlineData("public void Run() => Thread.Sleep(TimeSpan.FromSeconds(1));", "Thread.Sleep(TimeSpan.FromSeconds(1))", "Thread.Sleep")]
    public async Task A_delay_without_a_time_provider_is_reported(string member, string text, string name)
    {
        // Act
        var diagnostics = await DelayScenario.Production(member);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        DelayScenario.Text(diagnostic).ShouldBe(text);
        diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldStartWith(name, StringComparison.Ordinal);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData("public async Task Run(Func<bool> done, CancellationToken ct) { while (!done()) { await Task.Delay(10, ct); } }")]
    [InlineData("public async Task Run(Task work) => await Task.WhenAny(work, Task.Delay(1000));")]
    [InlineData("public Func<TimeSpan, CancellationToken, Task> Wait() => (wait, token) => Task.Delay(wait, token);")]
    public async Task Poll_intervals_timeouts_and_delegates_are_reported_in_production_code(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Production(member);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("public Func<TimeSpan, CancellationToken, Task> Wait() => Task.Delay;", "Task.Delay")]
    [InlineData("public static Task Use(Func<int, Task> wait) => wait(1); public Task Run() => Use(Task.Delay);", "Task.Delay")]
    [InlineData("public Action<int> Wait() => Thread.Sleep;", "Thread.Sleep")]
    public async Task A_method_group_without_a_time_provider_is_reported(string member, string text)
    {
        // Act
        var diagnostics = await DelayScenario.Production(member);

        // Assert
        DelayScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe(text);
    }

    [Theory]
    [InlineData("public async Task Run(CancellationToken ct) => await Task.Delay(TimeSpan.FromSeconds(1), _time, ct);")]
    [InlineData("public async Task Run() => await Task.Delay(TimeSpan.FromSeconds(1), Time);")]
    [InlineData("public Func<TimeSpan, TimeProvider, Task> Wait() => Task.Delay;")]
    [InlineData("public async Task Run(CancellationToken ct) => await Task.Delay(Timeout.Infinite, ct);")]
    [InlineData("public async Task Run(CancellationToken ct) => await Task.Delay(Timeout.InfiniteTimeSpan, ct);")]
    [InlineData("public async Task Run(CancellationToken ct) => await Task.Delay(-1, ct);")]
    [InlineData("public void Run() => Thread.Sleep(Timeout.Infinite);")]
    [InlineData("public async Task Run() => await Task.Yield();")]
    public async Task Provider_driven_and_infinite_waits_are_not_reported(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Production(member);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_type_of_its_own_named_like_the_system_types_is_not_reported()
    {
        // Act
        var diagnostics = await DelayScenario.Analyze("""
            namespace Custom
            {
                public static class Task { public static System.Threading.Tasks.Task Delay(int milliseconds) => System.Threading.Tasks.Task.CompletedTask; }
                public static class Thread { public static void Sleep(int milliseconds) { } }
                public static class Use { public static void Run() { Thread.Sleep(1); _ = Task.Delay(1); } }
            }
            """, []);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Generated_code_is_not_reported()
    {
        // Act
        var diagnostics = await DelayScenario.Production("public async Task Run() => await Task.Delay(100);", "Worker.g.cs");

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public async Task Run() => await Task.Delay(100);")]
    [InlineData("public Func<int, Task> Wait() => Task.Delay;")]
    public async Task A_compilation_that_references_xUnit_is_test_code_and_is_not_reported(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(
            DelayScenario.Source(member),
            [typeof(FactAttribute).Assembly]);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("NUnit.Framework", "TestAttribute")]
    [InlineData("Microsoft.VisualStudio.TestTools.UnitTesting", "TestMethodAttribute")]
    [InlineData("TUnit.Core", "TestAttribute")]
    public async Task A_compilation_that_declares_another_test_framework_is_test_code_and_is_not_reported(string ns, string attribute)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(
            $$"""
            namespace {{ns}} { public sealed class {{attribute}} : System.Attribute { } }
            public sealed class Worker { public async Task Run() => await Task.Delay(100); }
            """,
            []);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
