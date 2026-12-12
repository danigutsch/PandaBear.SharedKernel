using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests the SKSTYLE028 code fix that passes the TimeProvider in scope to Task.Delay.</summary>
public sealed class DelayCodeFixTests
{
    [Theory]
    [InlineData("Task.Delay(TimeSpan.FromSeconds(1), ct)", "Task.Delay(TimeSpan.FromSeconds(1), time, ct)")]
    [InlineData("Task.Delay(TimeSpan.FromSeconds(1))", "Task.Delay(TimeSpan.FromSeconds(1), time)")]
    [InlineData("Task.Delay(100, ct)", "Task.Delay(TimeSpan.FromMilliseconds(100), time, ct)")]
    [InlineData("Task.Delay(100)", "Task.Delay(TimeSpan.FromMilliseconds(100), time)")]
    public async Task Fix_passes_the_unique_in_scope_provider(string call, string replacement)
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create($$"""
            public class Poller { public async Task Wait(TimeProvider time, CancellationToken ct) => await {{call}}; }
            """);
        var diagnostic = await workspace.CreateDocumentDiagnostic("SKSTYLE028", call);

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem());
        var changed = await workspace.GetDocumentText();
        var diagnostics = await workspace.GetCompilationDiagnostics();

        // Assert
        changed.ShouldContain(replacement, StringComparison.Ordinal);
        diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public async Task Fix_uses_a_provider_field()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("""
            public class Poller
            {
                private readonly TimeProvider _clock = TimeProvider.System;

                public async Task Wait(CancellationToken ct) => await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            """);
        var diagnostic = await workspace.CreateDocumentDiagnostic("SKSTYLE028", "Task.Delay(TimeSpan.FromSeconds(1), ct)");

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem());
        var changed = await workspace.GetDocumentText();

        // Assert
        changed.ShouldContain("Task.Delay(TimeSpan.FromSeconds(1), _clock, ct)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_qualifies_TimeSpan_when_a_nested_type_hides_it()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("""
            public class Poller
            {
                public async Task Wait(TimeProvider time) => await Task.Delay(100);

                private sealed class TimeSpan;
            }
            """);
        var diagnostic = await workspace.CreateDocumentDiagnostic("SKSTYLE028", "Task.Delay(100)");

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem());
        var changed = await workspace.GetDocumentText();

        // Assert
        changed.ShouldContain("Task.Delay(global::System.TimeSpan.FromMilliseconds(100), time)", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public async Task Wait(CancellationToken ct) => await Task.Delay(100, ct);", "Task.Delay(100, ct)")]
    [InlineData("public async Task Wait(TimeProvider first, TimeProvider second, CancellationToken ct) => await Task.Delay(100, ct);", "Task.Delay(100, ct)")]
    [InlineData("public async Task Wait(TimeProvider? time, CancellationToken ct) => await Task.Delay(100, ct);", "Task.Delay(100, ct)")]
    [InlineData("public void Wait(TimeProvider time) => Thread.Sleep(100);", "Thread.Sleep(100)")]
    [InlineData("public Func<TimeSpan, CancellationToken, Task> Wait(TimeProvider time) => Task.Delay;", "Task.Delay")]
    [InlineData("public async Task Wait(TimeProvider time, CancellationToken ct) => await Task.Delay(cancellationToken: ct, millisecondsDelay: 100);", "Task.Delay(cancellationToken: ct, millisecondsDelay: 100)")]
    public async Task Fix_declines_missing_ambiguous_or_nullable_providers_sleeps_method_groups_and_named_arguments(string member, string marker)
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create($$"""
            #nullable enable
            public class Poller { {{member}} }
            """);
        var diagnostic = await workspace.CreateDocumentDiagnostic("SKSTYLE028", marker);

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);

        // Assert
        actions.ShouldBeEmpty();
    }
}
