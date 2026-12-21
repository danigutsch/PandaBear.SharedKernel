extern alias styleanalyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests the code actions, fix-all support and helper types of StyleCodeFixProvider using ad hoc Roslyn workspaces.</summary>
public sealed class StyleCodeFixProviderTests
{
    [Theory]
    [InlineData(Analyzers.StyleDiagnosticIds.MultipleTopLevelTypesPerFile)]
    [InlineData(Analyzers.StyleDiagnosticIds.NonSourceGeneratedLogging)]
    public async Task Analyzer_only_diagnostics_do_not_offer_code_actions(string diagnosticId)
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Sample
            {
                public void Execute()
                {
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, diagnosticId, "Execute()");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Success_only_result_fix_converts_command_and_preserves_direct_and_chained_callers()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public bool IsFailure => false;

                    public static Result Ok() => default;

                    public Result Bind(System.Func<Result> bind) => bind();

                    public System.Threading.Tasks.Task<Result> Bind(System.Func<System.Threading.Tasks.Task<Result>> bind) => bind();
                }
            }

            namespace Demo
            {
                public sealed class Workflow
                {
                    public SharedKernel.Results.Result RunDirect()
                    {
                        return Complete(/* preserve direct command */);
                    }

                    public SharedKernel.Results.Result RunChained(SharedKernel.Results.Result source)
                    {
                        return source.Bind(() => Complete());
                    }

                    public System.Threading.Tasks.Task<SharedKernel.Results.Result> RunAsyncChained(SharedKernel.Results.Result source)
                    {
                        return source.Bind(async () =>
                        {
                            await System.Threading.Tasks.Task.Yield();
                            return Complete();
                        });
                    }

                    public SharedKernel.Results.Result RunChecked()
                    {
                        var result = Complete();
                        if (result.IsFailure)
                        {
                            return result;
                        }

                        return SharedKernel.Results.Result.Ok();
                    }

                    private SharedKernel.Results.Result Complete()
                    {
                        MarkComplete();
                        return SharedKernel.Results.Result.Ok();
                    }

                    private void MarkComplete()
                    {
                    }
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("private void Complete()", StringComparison.Ordinal);
        fix.Text.ShouldContain("MarkComplete();", StringComparison.Ordinal);
        fix.Text.ShouldContain("public SharedKernel.Results.Result RunDirect()", StringComparison.Ordinal);
        fix.EquivalenceKey.ShouldBe("ConvertSuccessOnlyResultMethod");
        fix.Text.ShouldContain("source.Bind(() =>", StringComparison.Ordinal);
        fix.Text.ShouldContain("await System.Threading.Tasks.Task.Yield();", StringComparison.Ordinal);
        fix.Text.ShouldContain("Complete(/* preserve direct command */);", StringComparison.Ordinal);
        fix.Text.ShouldContain("global::SharedKernel.Results.Result.Ok()", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("return Complete();", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("result.IsFailure", StringComparison.Ordinal);
        fix.ShouldCompileWithoutErrors();
    }

    [Fact]
    public async Task Success_only_result_fix_converts_implicitly_private_commands()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo
            {
                public sealed class Workflow
                {
                    public SharedKernel.Results.Result Run()
                    {
                        return Complete();
                    }

                    SharedKernel.Results.Result Complete()
                    {
                        return SharedKernel.Results.Result.Ok();
                    }
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("void Complete()", StringComparison.Ordinal);
        fix.ShouldCompileWithoutErrors();
    }

    [Theory]
    [InlineData("Task")]
    [InlineData("ValueTask")]
    public async Task Success_only_async_result_fix_converts_commands_and_preserves_awaited_callers(string taskType)
    {
        // Arrange
        var source = $$"""
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public bool IsFailure => false;

                    public static Result Ok() => default;
                }
            }

            namespace Demo
            {
                public sealed class Workflow
                {
                    public async {{taskType}}<SharedKernel.Results.Result> RunDirect()
                    {
                        return await Complete();
                    }

                    public async {{taskType}}<SharedKernel.Results.Result> RunChecked()
                    {
                        var result = await Complete();
                        if (result.IsFailure)
                        {
                            return result;
                        }

                        return SharedKernel.Results.Result.Ok();
                    }

                    public System.Func<{{taskType}}<SharedKernel.Results.Result>> CreateCallback()
                    {
                        return async () =>
                        {
                            await Task.Yield();
                            return await Complete();
                        };
                    }

                    public async {{taskType}} RunIgnored()
                    {
                        await Complete();
                    }

                    private async {{taskType}}<SharedKernel.Results.Result> Complete()
                    {
                        await Task.Yield();
                        return SharedKernel.Results.Result.Ok();
                    }
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain($"private async global::System.Threading.Tasks.{taskType} Complete()", StringComparison.Ordinal);
        fix.Text.ShouldContain("await Complete();", StringComparison.Ordinal);
        fix.Text.ShouldContain("return global::SharedKernel.Results.Result.Ok();", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("return await Complete();", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("var result = await Complete();", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("result.IsFailure", StringComparison.Ordinal);
        fix.ShouldCompileWithoutErrors();
    }

    [Fact]
    public async Task Success_only_result_fix_is_not_offered_for_status_sensitive_methods()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result NoContent() => default;
                }
            }

            namespace Demo;

            public sealed class Workflow
            {
                private SharedKernel.Results.Result Complete()
                {
                    return SharedKernel.Results.Result.NoContent();
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod, "Complete()");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Success_only_result_fix_updates_callers_in_another_document()
    {
        // Arrange
        const string targetSource = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo
            {
                public sealed partial class Workflow
                {
                    private SharedKernel.Results.Result Complete()
                    {
                        return SharedKernel.Results.Result.Ok();
                    }
                }
            }
            """;
        const string callerSource = """
            namespace Demo;

            public sealed partial class Workflow
            {
                public SharedKernel.Results.Result Run()
                {
                    return Complete();
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(
            targetSource,
            Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod,
            "Complete()",
            otherDocument: ("Workflow.Caller.cs", callerSource));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.OtherDocumentText.ShouldContain("Complete();", StringComparison.Ordinal);
        fix.OtherDocumentText.ShouldContain("global::SharedKernel.Results.Result.Ok()", StringComparison.Ordinal);
        fix.OtherDocumentText.ShouldNotContain("return Complete();", StringComparison.Ordinal);
        fix.ShouldCompileWithoutErrors();
    }

    [Fact]
    public async Task Success_only_result_fix_preserves_nested_callback_edits_in_the_target_method()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo
            {
                public sealed class Workflow
                {
                    private SharedKernel.Results.Result Complete()
                    {
                        System.Func<SharedKernel.Results.Result> retry = () => Complete();
                        return SharedKernel.Results.Result.Ok();
                    }
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod, "Complete()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("private void Complete()", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("() => Complete()", StringComparison.Ordinal);
        fix.ShouldCompileWithoutErrors();
    }

    [Fact]
    public async Task Success_only_result_fix_is_not_offered_for_embedded_returns()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo;

            public sealed class Workflow
            {
                private SharedKernel.Results.Result Complete()
                {
                    return SharedKernel.Results.Result.Ok();
                }

                public SharedKernel.Results.Result Run(bool shouldComplete)
                {
                    if (shouldComplete)
                        return Complete();

                    return SharedKernel.Results.Result.Ok();
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod, "Complete()");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Success_only_async_result_fix_is_not_offered_for_embedded_awaits()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo;

            public sealed class Workflow
            {
                private async Task<SharedKernel.Results.Result> Complete()
                {
                    await Task.Yield();
                    return SharedKernel.Results.Result.Ok();
                }

                public async Task<SharedKernel.Results.Result> Run(bool shouldComplete)
                {
                    return shouldComplete
                        ? await Complete()
                        : SharedKernel.Results.Result.Ok();
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Task")]
    [InlineData("ValueTask")]
    public async Task Success_only_async_result_fix_is_not_offered_for_non_async_result_forwarders(string taskType)
    {
        // Arrange
        var source = $$"""
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo;

            public sealed class Workflow
            {
                private async {{taskType}}<SharedKernel.Results.Result> Complete()
                {
                    await Task.Yield();
                    return SharedKernel.Results.Result.Ok();
                }

                public {{taskType}}<SharedKernel.Results.Result> Forward()
                {
                    return Complete();
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Task")]
    [InlineData("ValueTask")]
    public async Task Success_only_async_generic_result_fix_is_not_offered(string taskType)
    {
        // Arrange
        var source = $$"""
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result<T> Ok<T>(T value) => default;
                }

                public readonly struct Result<T>
                {
                }
            }

            namespace Demo;

            public sealed class Workflow
            {
                private async {{taskType}}<SharedKernel.Results.Result<string>> Complete()
                {
                    await Task.Yield();
                    return SharedKernel.Results.Result.Ok("Theme");
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Success_only_result_fix_is_not_offered_when_command_has_multiple_success_returns()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo;

            public sealed class Workflow
            {
                private SharedKernel.Results.Result Complete(bool useAlternate)
                {
                    if (useAlternate)
                    {
                        return SharedKernel.Results.Result.Ok();
                    }

                    return SharedKernel.Results.Result.Ok();
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Success_only_result_fix_is_not_offered_when_method_is_used_as_a_method_group()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo;

            public sealed class Workflow
            {
                private SharedKernel.Results.Result Complete()
                {
                    return SharedKernel.Results.Result.Ok();
                }

                public System.Func<SharedKernel.Results.Result> CreateCallback()
                {
                    return Complete;
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Task")]
    [InlineData("ValueTask")]
    public async Task Success_only_async_result_fix_rewrites_expression_bodied_async_lambda_callers(string taskType)
    {
        // Arrange
        var source = $$"""
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo
            {
                public sealed class Workflow
                {
                    public System.Func<{{taskType}}<SharedKernel.Results.Result>> CreateCallback()
                    {
                        return async () => await Complete();
                    }

                    private async {{taskType}}<SharedKernel.Results.Result> Complete()
                    {
                        await Task.Yield();
                        return SharedKernel.Results.Result.Ok();
                    }
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("async () =>", StringComparison.Ordinal);
        fix.Text.ShouldContain("await Complete();", StringComparison.Ordinal);
        fix.Text.ShouldContain("return global::SharedKernel.Results.Result.Ok();", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("=> await Complete()", StringComparison.Ordinal);
        fix.ShouldCompileWithoutErrors();
    }

    [Fact]
    public async Task Success_only_result_fix_is_not_offered_for_awaitable_result_callers()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;

                    public ResultAwaiter GetAwaiter() => default;
                }

                public readonly struct ResultAwaiter : System.Runtime.CompilerServices.INotifyCompletion
                {
                    public bool IsCompleted => true;

                    public void OnCompleted(System.Action continuation)
                    {
                    }

                    public Result GetResult() => default;
                }
            }

            namespace Demo;

            public sealed class Workflow
            {
                private SharedKernel.Results.Result Complete()
                {
                    return SharedKernel.Results.Result.Ok();
                }

                public async Task<SharedKernel.Results.Result> Run()
                {
                    return await Complete();
                }
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod);

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Success_only_result_fix_is_not_offered_for_convertible_result_wrappers()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Results
            {
                public readonly struct Result
                {
                    public static Result Ok() => default;
                }
            }

            namespace Demo;

            public sealed class ResultWrapper
            {
                public bool IsFailure => true;

                public static implicit operator ResultWrapper(SharedKernel.Results.Result result) => new();

                public static implicit operator SharedKernel.Results.Result(ResultWrapper wrapper) => SharedKernel.Results.Result.Ok();
            }

            public sealed class Workflow
            {
                private SharedKernel.Results.Result Complete()
                {
                    return SharedKernel.Results.Result.Ok();
                }

                public SharedKernel.Results.Result Run()
                {
                    ResultWrapper result = Complete();
                    if (result.IsFailure)
                    {
                        return result;
                    }

                    return SharedKernel.Results.Result.Ok();
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod, "Complete()");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Async_suffix_fix_renames_method_and_reference()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public async Task<string> LoadAsync(CancellationToken ct)
                {
                    await Task.Yield();
                    return "VT-42";
                }

                public Task<string> Execute(CancellationToken ct)
                {
                    return LoadAsync(ct);
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.AsyncSuffix, "LoadAsync(CancellationToken ct)");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("Load(CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldContain("return Load(ct);", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("LoadAsync", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Async_suffix_fix_is_not_offered_when_target_name_would_conflict()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public async Task<string> LoadAsync(CancellationToken ct)
                {
                    await Task.Yield();
                    return "VT-42";
                }

                public Task<string> Load(CancellationToken ct)
                {
                    return Task.FromResult("existing");
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.AsyncSuffix, "LoadAsync(CancellationToken ct)");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Async_suffix_fix_is_not_offered_when_base_type_already_defines_target_name()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public abstract class BaseLoader
            {
                public virtual Task<string> Load(CancellationToken ct)
                {
                    return Task.FromResult("base");
                }
            }

            public sealed class TourLoader : BaseLoader
            {
                public async Task<string> LoadAsync(CancellationToken ct)
                {
                    await Task.Yield();
                    return "VT-42";
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.AsyncSuffix, "LoadAsync(CancellationToken ct)");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Async_suffix_fix_regroups_overloads_when_rename_would_split_overload_group()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(string route, CancellationToken ct)
                {
                    return Task.FromResult(route);
                }

                public Task<string> Execute(CancellationToken ct)
                {
                    return LoadAsync(ct);
                }

                public async Task<string> LoadAsync(CancellationToken ct)
                {
                    await Task.Yield();
                    return "VT-42";
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.AsyncSuffix, "LoadAsync(CancellationToken ct)");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("public async Task<string> Load(CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldContain("public Task<string> Load(string route, CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldContain("return Load(ct);", StringComparison.Ordinal);
        fix.Text.ShouldDeclareInOrder(
            "public async Task<string> Load(CancellationToken ct)",
            "public Task<string> Load(string route, CancellationToken ct)",
            "public Task<string> Execute");
    }

    [Fact]
    public async Task Async_suffix_fix_regroups_overloads_when_earlier_references_shift_declaration_position()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                private const string Prefix = nameof(LoadAsync) + nameof(LoadAsync);

                public Task<string> Load(string route, CancellationToken ct)
                {
                    return Task.FromResult(route + Prefix);
                }

                public Task<string> Execute(CancellationToken ct)
                {
                    return LoadAsync(ct);
                }

                public async Task<string> LoadAsync(CancellationToken ct)
                {
                    await Task.Yield();
                    return Prefix;
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.AsyncSuffix, "LoadAsync(CancellationToken ct)");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldNotContain("nameof(LoadAsync)", StringComparison.Ordinal);
        fix.Text.ShouldContain("nameof(Load)", StringComparison.Ordinal);
        fix.Text.ShouldDeclareInOrder(
            "public async Task<string> Load(CancellationToken ct)",
            "public Task<string> Load(string route, CancellationToken ct)",
            "public Task<string> Execute");
    }

    [Fact]
    public async Task Async_suffix_fix_orders_overloads_by_signature_shape()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(string route, CancellationToken ct)
                {
                    return Task.FromResult(route);
                }

                public Task<string> Load()
                {
                    return Task.FromResult("default");
                }

                public async Task<string> LoadAsync(CancellationToken ct)
                {
                    await Task.Yield();
                    return "VT-42";
                }

                public Task<string> Execute(CancellationToken ct)
                {
                    return LoadAsync(ct);
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.AsyncSuffix, "LoadAsync(CancellationToken ct)");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("Load(string route, CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldContain("Load(CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldContain("return Load(ct);", StringComparison.Ordinal);
        fix.Text.ShouldDeclareInOrder(
            "public Task<string> Load()",
            "public async Task<string> Load(CancellationToken ct)",
            "public Task<string> Load(string route, CancellationToken ct)");
    }

    [Fact]
    public async Task Async_suffix_fix_is_not_offered_for_override_methods()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public abstract class BaseReader : StringReader
            {
            }

            public sealed class DemoReader : BaseReader
            {
                public override Task<string?> ReadLineAsync()
                {
                    return Task.FromResult<string?>(string.Empty);
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.AsyncSuffix, "ReadLineAsync");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Async_suffix_fix_is_not_offered_for_interface_implementations()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class AsyncLifecycle : IAsyncDisposable
            {
                public ValueTask DisposeAsync()
                {
                    return ValueTask.CompletedTask;
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.AsyncSuffix, "DisposeAsync");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancellationToken_name_fix_renames_parameter_and_references()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken cancellationToken)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return Task.FromResult(\"VT-42\");
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "CancellationToken cancellationToken");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("Load(CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldContain("ct.ThrowIfCancellationRequested();", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("cancellationToken", StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellationToken_default_value_fix_removes_default_literal()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken ct = default)
                {
                    return Task.FromResult("VT-42");
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken ct = default");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("Load(CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("ct = default", StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellationToken_default_value_fix_removes_default_expression()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken ct = default(CancellationToken))
                {
                    return Task.FromResult("VT-42");
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken ct = default(CancellationToken)");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("Load(CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("default(CancellationToken)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellationToken_default_value_fix_removes_interface_default_literal()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public interface ITourLoader
            {
                Task<string> Load(CancellationToken ct = default);
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken ct = default");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("Load(CancellationToken ct);", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("ct = default", StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellationToken_default_value_fix_preserves_trailing_comments()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken ct /* preserved */ = default)
                {
                    return Task.FromResult("VT-42");
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken ct /* preserved */ = default");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("/* preserved */", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("= default", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static Task<string> Use(TourLoader loader) => loader.Load();")]
    [InlineData("public static Task<string>? Use(TourLoader? loader) => loader?.Load();")]
    [InlineData("public static string Use(TourLoader loader) => string.Concat(loader.Load().Result, loader.Load(default).Result);")]
    public async Task CancellationToken_default_value_fix_is_not_offered_when_a_caller_relies_on_it(string member)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public class TourLoader(string region, CancellationToken stop = default)
            {
                public string Region { get; } = stop.IsCancellationRequested ? "" : region;

                public Task<string> Load(CancellationToken ct = default) => Task.FromResult("VT-42");

                public Task<string> Load(int id, CancellationToken token) => Task.FromResult("VT-43");
            }

            public static class Caller
            {
                private static Task<T> Run<T>(Func<CancellationToken, Task<T>> load, CancellationToken ct = default) => load(ct);

                {{member}}
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken ct = default");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public static Task<string> Use(TourLoader loader, CancellationToken ct) => loader.Load(ct);")]
    [InlineData("public static Task<string> Use(TourLoader loader) => loader.Load(ct: CancellationToken.None);")]
    [InlineData("public static Task<string> Use(TourLoader loader) => Run(loader.Load);")]
    [InlineData("public static string Use() => nameof(TourLoader.Load);")]
    public async Task CancellationToken_default_value_fix_is_offered_when_every_caller_passes_a_token(string member)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public class TourLoader(string region, CancellationToken stop = default)
            {
                public string Region { get; } = stop.IsCancellationRequested ? "" : region;

                public Task<string> Load(CancellationToken ct = default) => Task.FromResult("VT-42");

                public Task<string> Load(int id, CancellationToken token) => Task.FromResult("VT-43");
            }

            public static class Caller
            {
                private static Task<T> Run<T>(Func<CancellationToken, Task<T>> load, CancellationToken ct = default) => load(ct);

                {{member}}
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken ct = default");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldHaveSingleItem().EquivalenceKey.ShouldBe("RemoveCancellationTokenDefaultValue");
    }

    [Theory]
    [InlineData("public static TourLoader Use() => new(\"north\");")]
    [InlineData("public static TourLoader Use() => new TourLoader(\"north\");")]
    [InlineData("private sealed class NorthLoader() : TourLoader(\"north\");")]
    [InlineData("private sealed class NorthLoader : TourLoader { public NorthLoader() : base(\"north\") { } }")]
    public async Task CancellationToken_default_value_fix_is_not_offered_when_a_constructor_call_relies_on_it(string member)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public class TourLoader(string region, CancellationToken stop = default)
            {
                public string Region { get; } = stop.IsCancellationRequested ? "" : region;

                public Task<string> Load(CancellationToken ct = default) => Task.FromResult("VT-42");

                public Task<string> Load(int id, CancellationToken token) => Task.FromResult("VT-43");
            }

            public static class Caller
            {
                private static Task<T> Run<T>(Func<CancellationToken, Task<T>> load, CancellationToken ct = default) => load(ct);

                {{member}}
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken stop = default");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public static TourLoader Use(CancellationToken ct) => new(\"north\", ct);")]
    public async Task CancellationToken_default_value_fix_is_offered_when_every_constructor_call_passes_a_token(string member)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            public class TourLoader(string region, CancellationToken stop = default)
            {
                public string Region { get; } = stop.IsCancellationRequested ? "" : region;

                public Task<string> Load(CancellationToken ct = default) => Task.FromResult("VT-42");

                public Task<string> Load(int id, CancellationToken token) => Task.FromResult("VT-43");
            }

            public static class Caller
            {
                private static Task<T> Run<T>(Func<CancellationToken, Task<T>> load, CancellationToken ct = default) => load(ct);

                {{member}}
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken stop = default");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task CancellationToken_default_value_fix_is_not_offered_when_preceding_parameter_is_optional()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public interface ITourLoader
            {
                Task<string> Load(string? route = null, CancellationToken ct = default);
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue, "CancellationToken ct = default");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancellationToken_name_fix_is_not_offered_when_ct_already_exists()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(string ct, CancellationToken cancellationToken)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return Task.FromResult(ct);
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "CancellationToken cancellationToken");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancellationToken_name_fix_is_not_offered_when_containing_method_declares_local_ct()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken cancellationToken)
                {
                    var ct = string.Empty;
                    cancellationToken.ThrowIfCancellationRequested();
                    return Task.FromResult(ct);
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "CancellationToken cancellationToken");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancellationToken_name_fix_is_not_offered_when_containing_method_declares_foreach_ct()
    {
        // Arrange
        const string source = """
            namespace Demo;

            using System.Collections.Generic;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken cancellationToken)
                {
                    foreach (var ct in new[] { "VT-42" })
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return Task.FromResult(ct);
                    }

                    return Task.FromResult(string.Empty);
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "CancellationToken cancellationToken");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancellationToken_name_fix_is_not_offered_when_containing_method_declares_local_function_ct()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken cancellationToken)
                {
                    Task<string> ct() => Task.FromResult("VT-42");
                    cancellationToken.ThrowIfCancellationRequested();
                    return ct();
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "CancellationToken cancellationToken");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancellationToken_name_fix_ignores_ct_declared_inside_nested_lambda()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken cancellationToken)
                {
                    System.Func<string> nested = () =>
                    {
                        var ct = "nested";
                        return ct;
                    };

                    cancellationToken.ThrowIfCancellationRequested();
                    return Task.FromResult(nested());
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "CancellationToken cancellationToken");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("Load(CancellationToken ct)", StringComparison.Ordinal);
        fix.Text.ShouldContain("var ct = \"nested\";", StringComparison.Ordinal);
        fix.Text.ShouldContain("ct.ThrowIfCancellationRequested();", StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellationToken_name_fix_is_not_offered_when_simple_lambda_body_declares_ct()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public System.Func<CancellationToken, string> Build()
                {
                    return cancellationToken =>
                    {
                        var ct = "lambda";
                        cancellationToken.ThrowIfCancellationRequested();
                        return ct;
                    };
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "cancellationToken");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancellationToken_name_fix_is_not_offered_when_containing_method_declares_catch_ct()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken cancellationToken)
                {
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                    catch (System.Exception ct)
                    {
                        return Task.FromResult(ct.Message);
                    }

                    return Task.FromResult("VT-42");
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "CancellationToken cancellationToken");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancellationToken_name_fix_is_not_offered_when_containing_method_declares_pattern_ct()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(CancellationToken cancellationToken)
                {
                    object message = "VT-42";
                    if (message is string ct)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return Task.FromResult(ct);
                    }

                    return Task.FromResult(string.Empty);
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.CancellationTokenParameterName, "CancellationToken cancellationToken");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public void Fixable_diagnostic_IDs_match_registered_style_fixes()
    {
        // Arrange
        CodeFixProvider provider = new StyleCodeFixProvider();

        // Act
        var diagnosticIds = provider.FixableDiagnosticIds.ToArray();

        // Assert
        diagnosticIds.ShouldBe([
                Analyzers.StyleDiagnosticIds.AsyncSuffix,
                Analyzers.StyleDiagnosticIds.CancellationTokenParameterName,
                Analyzers.StyleDiagnosticIds.CancellationTokenDefaultValue,
                Analyzers.StyleDiagnosticIds.GenericTypeNameSuffix,
                Analyzers.StyleDiagnosticIds.BroadOperationCanceledExceptionFilter,
                Analyzers.StyleDiagnosticIds.DomainEventSuffix,
                Analyzers.StyleDiagnosticIds.IntegrationEventSuffix,
                Analyzers.StyleDiagnosticIds.SuccessOnlyResultMethod,
                Analyzers.StyleDiagnosticIds.DirectCurrentTime,
                Analyzers.StyleDiagnosticIds.CaseInsensitiveJsonContext,
                Analyzers.StyleDiagnosticIds.FileNameMismatch,
                Analyzers.StyleDiagnosticIds.GuardedResultProjection,
                Analyzers.StyleDiagnosticIds.ElidedAwait,
                Analyzers.StyleDiagnosticIds.UnrestoredPragma,
                Analyzers.StyleDiagnosticIds.DynamicType,
                Analyzers.StyleDiagnosticIds.DelayWithoutTimeProvider,
                Analyzers.StyleDiagnosticIds.InternalMemberOfInternalType,
                Analyzers.StyleDiagnosticIds.SuppressionLiteral,
                Analyzers.StyleDiagnosticIds.AwaitMemberAccess
            ]);
    }

    [Fact]
    public async Task Generic_type_suffix_fix_renames_type_and_references()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Result
            {
            }

            public sealed class ResultOfT<T>
            {
            }

            public sealed class Consumer
            {
                public ResultOfT<string> Load() => new ResultOfT<string>();
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.GenericTypeNameSuffix, "ResultOfT<T>");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("public sealed class Result<T>", StringComparison.Ordinal);
        fix.Text.ShouldContain("public Result<string> Load() => new Result<string>();", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("ResultOfT", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generic_type_suffix_fix_is_not_offered_when_same_arity_type_exists()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Result<T>
            {
            }

            public sealed class ResultGeneric<T>
            {
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.GenericTypeNameSuffix, "ResultGeneric<T>");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Generic_type_suffix_fix_is_not_offered_for_nested_type()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class ResultFactory
            {
                public sealed class ResultOfT<T>
                {
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.GenericTypeNameSuffix, "ResultOfT<T>");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Generic_delegate_suffix_fix_renames_delegate_and_references()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public delegate void ResultHandlerOfT<T>(T value);

            public sealed class Consumer
            {
                public ResultHandlerOfT<string> Handler { get; } = static _ => { };
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.GenericTypeNameSuffix, "ResultHandlerOfT<T>");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("public delegate void ResultHandler<T>(T value);", StringComparison.Ordinal);
        fix.Text.ShouldContain("public ResultHandler<string> Handler", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("ResultHandlerOfT", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Domain_event_suffix_fix_renames_type_and_references()
    {
        // Arrange
        const string source = """
            namespace SharedKernel.Domain
            {
                public interface IDomainEvent;
            }

            namespace Demo;

            public sealed record TourCreated(System.Guid TourId) : SharedKernel.Domain.IDomainEvent;

            public sealed class Consumer
            {
                public TourCreated Create() => new(System.Guid.NewGuid());
            }
            """;
        var scenario = await StyleFixScenario.Reported(source, Analyzers.StyleDiagnosticIds.DomainEventSuffix);

        scenario.Diagnostic.Location.SourceSpan.Length.ShouldBe("TourCreated".Length);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("public sealed record TourCreatedDomainEvent(System.Guid TourId) : SharedKernel.Domain.IDomainEvent;", StringComparison.Ordinal);
        fix.Text.ShouldContain("public TourCreatedDomainEvent Create() => new(System.Guid.NewGuid());", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("TourCreated ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Domain_event_suffix_fix_is_not_offered_when_target_type_exists()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed record TourCreated(System.Guid TourId);

            public sealed record TourCreatedDomainEvent(System.Guid TourId);
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.DomainEventSuffix, "TourCreated(System.Guid TourId)");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("OrderPlaced", "OrderPlacedIntegrationEvent")]
    [InlineData("OrderPlacedEvent", "OrderPlacedIntegrationEvent")]
    [InlineData("OrderEventLog", "OrderEventLogIntegrationEvent")]
    public async Task Integration_event_suffix_fix_renames_type_and_references(string name, string expectedName)
    {
        // Arrange
        var source = $$"""
            namespace SharedKernel.Messaging.IntegrationEvents
            {
                public interface IIntegrationEvent;
            }

            namespace Demo
            {
                public sealed record {{name}}(System.Guid OrderId) : SharedKernel.Messaging.IntegrationEvents.IIntegrationEvent;

                public sealed class Consumer
                {
                    public {{name}} Create() => new(System.Guid.NewGuid());
                }
            }
            """;
        var publisherSource =
            $$"""
            namespace Demo;

            public sealed class Publisher
            {
                public object Publish() => new {{name}}(System.Guid.Empty);
            }
            """;
        var scenario = await StyleFixScenario.ReportedByOptInRule(
            source,
            Analyzers.StyleDiagnosticIds.IntegrationEventSuffix,
            otherDocument: ("Publisher.cs", publisherSource));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Title.ShouldBe($"Rename to '{expectedName}'");
        fix.EquivalenceKey.ShouldBe($"RenameIntegrationEventType:{expectedName}");
        fix.Text.ShouldContain($"public sealed record {expectedName}(System.Guid OrderId) : SharedKernel.Messaging.IntegrationEvents.IIntegrationEvent;", StringComparison.Ordinal);
        fix.Text.ShouldContain($"public {expectedName} Create() => new(System.Guid.NewGuid());", StringComparison.Ordinal);
        fix.OtherDocumentText.ShouldContain($"new {expectedName}(System.Guid.Empty)", StringComparison.Ordinal);
        fix.ShouldCompileWithoutErrors();
    }

    [Theory]
    [InlineData("public sealed record OrderPlaced(System.Guid OrderId); public sealed record OrderPlacedIntegrationEvent(System.Guid OrderId);", "OrderPlaced(System.Guid OrderId)")]
    [InlineData("public sealed class OrderEvents { public sealed record Placed(System.Guid OrderId); }", "Placed(System.Guid OrderId)")]
    [InlineData("public enum OrderPlaced { None }", "OrderPlaced")]
    public async Task Integration_event_suffix_fix_is_not_offered_when_the_rename_is_unsafe(string declarations, string marker)
    {
        // Arrange
        var source = $$"""
            namespace Demo;

            {{declarations}}
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.IntegrationEventSuffix, marker);

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public void Fix_all_is_advertised_for_safe_style_diagnostics()
    {
        // Arrange
        var provider = new StyleCodeFixProvider();

        // Act
        var supportedDiagnosticIds = provider.GetFixAllProvider()
            .GetSupportedFixAllDiagnosticIds(provider)
            .ToArray();

        // Assert
        supportedDiagnosticIds.ShouldBe([
                Analyzers.StyleDiagnosticIds.AsyncSuffix,
                Analyzers.StyleDiagnosticIds.GuardedResultProjection,
                Analyzers.StyleDiagnosticIds.ElidedAwait,
                Analyzers.StyleDiagnosticIds.InternalMemberOfInternalType,
                Analyzers.StyleDiagnosticIds.SuppressionLiteral
            ]);
    }

    [Fact]
    public void Fix_all_provider_throws_when_original_provider_is_null()
    {
        // Arrange
        var fixAllProvider = new StyleCodeFixProvider().GetFixAllProvider();

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => fixAllProvider.GetSupportedFixAllDiagnosticIds(null!)));

        // Assert
        exception.ParamName.ShouldBe("originalCodeFixProvider");
    }

    [Fact]
    public void Fix_all_provider_exposes_the_batch_fixer_scopes()
    {
        // Arrange
        var fixAllProvider = new StyleCodeFixProvider().GetFixAllProvider();

        // Act
        var supportedScopes = fixAllProvider.GetSupportedFixAllScopes()
            .OrderBy(static scope => scope)
            .ToArray();
        var expectedScopes = WellKnownFixAllProviders.BatchFixer
            .GetSupportedFixAllScopes()
            .OrderBy(static scope => scope)
            .ToArray();

        // Assert
        supportedScopes.ShouldBe(expectedScopes);
    }

    [Fact]
    public async Task Organizer_returns_original_solution_when_document_is_missing()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> LoadAsync(CancellationToken ct) => Task.FromResult(string.Empty);
            }
            """;
        using var workspace = new AdhocWorkspace();
        var project = StyleCodeFixProviderTestsHelpers.CreateProject(workspace, source, out var documentId);
        var document = project.GetDocument(documentId).ShouldBeOfType<Document>();
        var root = await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken);
        _ = root.ShouldNotBeNull();
        var targetMethod = root.DescendantNodes().OfType<MethodDeclarationSyntax>().ShouldHaveSingleItem();

        // Act
        var organizedSolution = await StyleCodeFixProviderTestsHelpers.OrganizeOverloads(
            workspace.CurrentSolution,
            DocumentId.CreateNewId(project.Id),
            targetMethod,
            updatedName: "Load",
            TestContext.Current.CancellationToken);

        // Assert
        organizedSolution.ShouldBeSameAs(workspace.CurrentSolution);
    }

    [Fact]
    public async Task Organizer_returns_original_solution_when_target_method_is_not_found_in_document()
    {
        // Arrange
        using var workspace = new AdhocWorkspace();
        var sourceProject = StyleCodeFixProviderTestsHelpers.CreateProject(
            workspace,
            """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> LoadAsync(CancellationToken ct) => Task.FromResult(string.Empty);
            }
            """,
            out var sourceDocumentId);
        var otherProject = StyleCodeFixProviderTestsHelpers.CreateProject(
            workspace,
            """
            namespace Demo;

            public sealed class OtherLoader
            {
                public Task<string> Execute(CancellationToken ct) => Task.FromResult(string.Empty);
            }
            """,
            out var otherDocumentId,
            assemblyName: "SharedKernel.Style.CodeFixes.Tests.Unit.Other");
        var sourceDocument = sourceProject.GetDocument(sourceDocumentId).ShouldBeOfType<Document>();
        var sourceRoot = await sourceDocument.GetSyntaxRootAsync(TestContext.Current.CancellationToken);
        _ = sourceRoot.ShouldNotBeNull();
        var targetMethod = sourceRoot.DescendantNodes().OfType<MethodDeclarationSyntax>().ShouldHaveSingleItem();

        // Act
        var organizedSolution = await StyleCodeFixProviderTestsHelpers.OrganizeOverloads(
            workspace.CurrentSolution,
            otherDocumentId,
            targetMethod,
            updatedName: "Load",
            TestContext.Current.CancellationToken);

        // Assert
        organizedSolution.ShouldBeSameAs(workspace.CurrentSolution);
        otherProject.GetDocument(otherDocumentId).ShouldNotBeNull();
    }

    [Fact]
    public async Task Organizer_returns_original_solution_when_target_method_syntaxtree_differs_from_document()
    {
        // Arrange
        using var workspace = new AdhocWorkspace();
        var project = StyleCodeFixProviderTestsHelpers.CreateProject(
            workspace,
            """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> LoadAsync(CancellationToken ct) => Task.FromResult(string.Empty);
            }
            """,
            out var documentId,
            assemblyName: "SharedKernel.Style.CodeFixes.Tests.Unit.SyntaxTreeMismatch");
        var document = project.GetDocument(documentId).ShouldBeOfType<Document>();
        var detachedTree = CSharpSyntaxTree.ParseText(
            """
            namespace Demo;

            public sealed class DetachedLoader
            {
                public Task<string> LoadAsync(CancellationToken ct) => Task.FromResult(string.Empty);
            }
            """,
            new CSharpParseOptions(LanguageVersion.Preview),
            cancellationToken: TestContext.Current.CancellationToken);
        var detachedRoot = await detachedTree.GetRootAsync(TestContext.Current.CancellationToken);
        var detachedMethod = detachedRoot.DescendantNodes().OfType<MethodDeclarationSyntax>().ShouldHaveSingleItem();

        // Act
        var organizedSolution = await StyleCodeFixProviderTestsHelpers.OrganizeOverloads(
            workspace.CurrentSolution,
            documentId,
            detachedMethod,
            updatedName: "Load",
            TestContext.Current.CancellationToken);

        // Assert
        organizedSolution.ShouldBeSameAs(workspace.CurrentSolution);
        _ = document.ShouldNotBeNull();
    }

    [Fact]
    public async Task Organizer_orders_overloads_with_params_modifier_before_non_params()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(string[] values) => Task.FromResult(string.Empty);
                public Task<string> Execute(CancellationToken ct) => Task.FromResult(string.Empty);
                public Task<string> Load(params string[] values) => Task.FromResult(string.Empty);
            }
            """;
        using var scenario = await OverloadOrganizerScenario.TargetingOnly(
            source,
            "SharedKernel.Style.CodeFixes.Tests.Unit.Params",
            static method => method.Identifier.ValueText == "Load" && method.ParameterList.Parameters[0].Modifiers.Count > 0);

        // Act
        var updatedText = await scenario.Organize("Load");

        // Assert
        updatedText.ShouldDeclareInOrder("Load(params string[] values)", "Load(string[] values)");
    }

    [Fact]
    public async Task Renamed_method_match_returns_false_when_original_symbol_is_not_a_method()
    {
        // Arrange
        using var workspace = new AdhocWorkspace();
        var project = StyleCodeFixProviderTestsHelpers.CreateProject(
            workspace,
            """
            namespace Demo;

            public sealed class TourLoader
            {
                public int Value { get; } = 42;

                public Task<string> Load(CancellationToken ct) => Task.FromResult(string.Empty);
            }
            """,
            out var documentId,
            assemblyName: "SharedKernel.Style.CodeFixes.Tests.Unit.SymbolMatch");
        var document = project.GetDocument(documentId).ShouldBeOfType<Document>();
        var semanticModel = await document.GetSemanticModelAsync(TestContext.Current.CancellationToken);
        _ = semanticModel.ShouldNotBeNull();
        var root = await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken);
        _ = root.ShouldNotBeNull();
        var candidateMethod = root.DescendantNodes().OfType<MethodDeclarationSyntax>().ShouldHaveSingleItem();
        var candidateMethodSymbol = semanticModel.GetDeclaredSymbol(candidateMethod, TestContext.Current.CancellationToken);
        _ = candidateMethodSymbol.ShouldNotBeNull();
        var propertyDeclaration = root.DescendantNodes().OfType<PropertyDeclarationSyntax>().ShouldHaveSingleItem();
        var propertySymbol = semanticModel.GetDeclaredSymbol(propertyDeclaration, TestContext.Current.CancellationToken);
        _ = propertySymbol.ShouldNotBeNull();

        // Act
        var isMatch = StyleCodeFixProviderTestsHelpers.InvokeIsRenamedMethodMatch(
            candidateMethodSymbol,
            propertySymbol,
            updatedName: "Load");

        // Assert
        isMatch.ShouldBeFalse();
    }

    [Fact]
    public async Task Organizer_orders_overloads_by_ref_kind_when_parameter_count_and_type_match()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load(out int value) { value = 0; return Task.FromResult(string.Empty); }
                public Task<string> Execute(CancellationToken ct) => Task.FromResult(string.Empty);
                public Task<string> Load(ref int value) => Task.FromResult(string.Empty);
                public Task<string> Load(int value) => Task.FromResult(string.Empty);
                public Task<string> Load(in int value) => Task.FromResult(string.Empty);
            }
            """;
        using var scenario = await OverloadOrganizerScenario.TargetingFirstMethod(source, "SharedKernel.Style.CodeFixes.Tests.Unit.RefKinds");

        // Act
        var updatedText = await scenario.Organize("Load");

        // Assert
        updatedText.ShouldDeclareInOrder("Load(int value)", "Load(ref int value)", "Load(out int value)", "Load(in int value)");
    }

    [Fact]
    public async Task Organizer_orders_generic_overloads_after_non_generic_overloads_with_same_parameter_count()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class TourLoader
            {
                public Task<string> Load<T>(T value) => Task.FromResult(string.Empty);
                public Task<string> Execute(CancellationToken ct) => Task.FromResult(string.Empty);
                public Task<string> Load(string value) => Task.FromResult(string.Empty);
            }
            """;
        using var scenario = await OverloadOrganizerScenario.TargetingFirstMethod(source, "SharedKernel.Style.CodeFixes.Tests.Unit.Generic");

        // Act
        var updatedText = await scenario.Organize("Load");

        // Assert
        updatedText.ShouldDeclareInOrder("Load(string value)", "Load<T>(T value)");
    }

    [Fact]
    public async Task Broad_operation_cancelled_exception_filter_fix_uses_shared_helper()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Consumer
            {
                public void Handle(CancellationToken ct)
                {
                    try
                    {
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                    }
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.BroadOperationCanceledExceptionFilter, "ex is not OperationCanceledException");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("using SharedKernel.BuildingBlocks;", StringComparison.Ordinal);
        fix.Text.ShouldContain("catch (Exception ex) when (ex.ShouldHandleAsFailure(ct))", StringComparison.Ordinal);
        fix.Text.ShouldNotContain("ex is not OperationCanceledException", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Broad_operation_cancelled_exception_filter_fix_does_not_duplicate_existing_using()
    {
        // Arrange
        const string source = """
            using SharedKernel.BuildingBlocks;

            namespace Demo;

            public sealed class Consumer
            {
                public void Handle(CancellationToken ct)
                {
                    try
                    {
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                    }
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.BroadOperationCanceledExceptionFilter, "ex is not OperationCanceledException");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.LastIndexOf("using SharedKernel.BuildingBlocks;", StringComparison.Ordinal).ShouldBe(fix.Text.IndexOf("using SharedKernel.BuildingBlocks;", StringComparison.Ordinal));
        fix.Text.ShouldContain("catch (Exception ex) when (ex.ShouldHandleAsFailure(ct))", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Broad_operation_cancelled_exception_filter_without_ct_has_no_code_fix()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Consumer
            {
                public void Handle(CancellationToken cancellationToken)
                {
                    try
                    {
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                    }
                }
            }
            """;
        var scenario = await StyleFixScenario.AtMarker(source, Analyzers.StyleDiagnosticIds.BroadOperationCanceledExceptionFilter, "ex is not OperationCanceledException");

        // Act
        var codeActions = await scenario.OfferFixes();

        // Assert
        codeActions.ShouldBeEmpty();
    }

}
