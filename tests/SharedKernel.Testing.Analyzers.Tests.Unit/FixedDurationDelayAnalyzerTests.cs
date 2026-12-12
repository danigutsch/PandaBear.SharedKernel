using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests SKTEST026, which reports a finite Thread.Sleep or Task.Delay in a test project.</summary>
public sealed class FixedDurationDelayAnalyzerTests
{
    private const string DiagnosticId = TestingDiagnosticIds.FixedDurationDelay;

    [Theory]
    [InlineData("await Task.Delay(100);", "Task.Delay(100)", "Task.Delay")]
    [InlineData("await Task.Delay(TimeSpan.FromSeconds(1), ct);", "Task.Delay(TimeSpan.FromSeconds(1), ct)", "Task.Delay")]
    [InlineData("await Task.Delay(delay: TimeSpan.Zero, cancellationToken: ct);", "Task.Delay(delay: TimeSpan.Zero, cancellationToken: ct)", "Task.Delay")]
    [InlineData("Thread.Sleep(50);", "Thread.Sleep(50)", "Thread.Sleep")]
    [InlineData("Thread.Sleep(TimeSpan.FromMilliseconds(milliseconds));", "Thread.Sleep(TimeSpan.FromMilliseconds(milliseconds))", "Thread.Sleep")]
    [InlineData("await Task.Delay(milliseconds);", "Task.Delay(milliseconds)", "Task.Delay")]
    [InlineData("byte pause = 5; Thread.Sleep(pause);", "Thread.Sleep(pause)", "Thread.Sleep")]
    public async Task A_finite_delay_in_test_code_is_reported(string statement, string reported, string subject)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.DelaySource(statement));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        SkipAndDelayScenario.Text(diagnostic).ShouldBe(reported);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe($"{subject} waits a fixed time; wait for the condition the test needs instead");
    }

    [Theory]
    [InlineData("await Task.Delay(Timeout.InfiniteTimeSpan, ct);")]
    [InlineData("await Task.Delay(Timeout.Infinite, ct);")]
    [InlineData("await Task.Delay(-1, ct);")]
    [InlineData("Thread.Sleep(Timeout.Infinite);")]
    [InlineData("Thread.Sleep(Timeout.InfiniteTimeSpan);")]
    [InlineData("await Task.Delay(TimeSpan.FromSeconds(1), clock, ct);")]
    [InlineData("await Task.Yield();")]
    [InlineData("await new Waiter().Delay(100);")]
    public async Task Infinite_waits_provider_driven_delays_and_other_calls_are_not_reported(string statement)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.DelaySource(statement));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("while (milliseconds > 0) { await Task.Delay(20, ct); milliseconds--; }")]
    [InlineData("do { await Task.Delay(20, ct); } while (!ct.IsCancellationRequested);")]
    [InlineData("for (var attempt = 0; attempt < 10 && !ct.IsCancellationRequested; attempt++) { await Task.Delay(20, ct); }")]
    [InlineData("for (;;) { if (ct.IsCancellationRequested) { return; } await Task.Delay(20, ct); }")]
    [InlineData("while (milliseconds > 0) { if (milliseconds == 1) { Thread.Sleep(5); } milliseconds--; }")]
    [InlineData("for (var attempt = 0; attempt < 100; attempt++) { if (ct.IsCancellationRequested) { return; } await Task.Delay(50, ct); }")]
    [InlineData("foreach (var step in new[] { 1, 2 }) { if (ct.IsCancellationRequested) { break; } await Task.Delay(step, ct); }")]
    [InlineData("await Task.WhenAny(Task.CompletedTask, Task.Delay(TimeSpan.FromSeconds(1), ct));")]
    [InlineData("_ = await Task.WhenAny(Task.CompletedTask, Task.CompletedTask, Task.Delay(100, ct));")]
    [InlineData("_ = await Task.WhenAny([Task.CompletedTask, Task.Delay(100, ct)]);")]
    public async Task A_poll_interval_or_a_timeout_is_not_reported(string statement)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.DelaySource(statement));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("for (var attempt = 0; attempt < 3; attempt++) { await Task.Delay(20, ct); }", "Task.Delay(20, ct)")]
    [InlineData("foreach (var step in new[] { 1, 2 }) { await Task.Delay(step, ct); }", "Task.Delay(step, ct)")]
    [InlineData("for (var attempt = 0; attempt < 3; attempt++) { switch (attempt) { case 1: break; } await Task.Delay(20, ct); }", "Task.Delay(20, ct)")]
    [InlineData("for (var attempt = 0; attempt < 3; attempt++) { Func<int> pick = () => { return attempt; }; await Task.Delay(20, ct); }", "Task.Delay(20, ct)")]
    [InlineData("await Task.WhenAll(Task.Delay(100, ct));", "Task.Delay(100, ct)")]
    [InlineData("while (milliseconds > 0) { Func<Task> wait = () => Task.Delay(20, ct); milliseconds--; }", "Task.Delay(20, ct)")]
    public async Task A_counted_loop_a_join_or_a_deferred_delay_is_reported(string statement, string reported)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.DelaySource(statement));

        // Assert
        SkipAndDelayScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe(reported);
    }

    [Theory]
    [InlineData("""
        public sealed class FakeServer
        {
            public async Task Reply(CancellationToken ct) => await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }

        public sealed class ServerTests
        {
            [Fact]
            public Task Replies() => new FakeServer().Reply(CancellationToken.None);
        }
        """)]
    [InlineData("""
        public static class Slow
        {
            public static void Pause() => Thread.Sleep(100);
        }
        """)]
    public async Task A_test_double_outside_a_test_class_is_not_reported(string source)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""
        public sealed class ServerTests
        {
            [Fact]
            public Task Replies() => Pause();

            private static Task Pause() => Task.Delay(100);
        }
        """)]
    [InlineData("""
        public sealed class ServerTests
        {
            [Fact]
            public Task Replies() => new Server().Pause();

            private sealed class Server
            {
                public Task Pause() => Task.Delay(100);
            }
        }
        """)]
    [InlineData("""
        public abstract class ServerTestsBase
        {
            [Fact]
            public void Replies() { }
        }

        public sealed class ServerTests : ServerTestsBase
        {
            public Task Pause() => Task.Delay(100);
        }
        """)]
    [InlineData("""
        public sealed class DatabaseFactAttribute : FactAttribute;

        public sealed class ServerTests
        {
            [DatabaseFact]
            public Task Replies() => Task.Delay(100);
        }
        """)]
    public async Task A_delay_in_a_test_class_its_base_or_a_nested_type_is_reported(string source)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, source);

        // Assert
        SkipAndDelayScenario.Text(diagnostics.ShouldHaveSingleItem()).ShouldBe("Task.Delay(100)");
    }

    [Fact]
    public async Task A_production_project_is_not_checked()
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, SkipAndDelayScenario.DelaySource("await Task.Delay(100);", attribute: string.Empty), referenceXunit: false);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
