using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using SharedKernel.Mediator.GeneratorTests;

namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Tests the generated discovery report and the diagnostics the generator raises while discovering requests, handlers, pipelines and notifications.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DiscoveryCapability)]
public sealed class GeneratorDiscoveryReportTests
{
    [Fact]
    public void Generate_discovery_report_single_project_counts()
    {
        // Arrange
        var source = TestSources.ModuleHeader
            + TestSources.CreateTourWithHandler
            + TestSources.CreateTourValidationBehavior
            + TestSources.TourCreatedWithHandler
            + TestSources.StreamToursWithHandler;

        // Act
        var generatedSource = GeneratorTestHarness.GenerateSource(source);

        // Assert
        GeneratorSnapshotVerifier.Verify(generatedSource);
        generatedSource.ShouldContain("RequestCount = 1;", StringComparison.Ordinal);
        generatedSource.ShouldContain("HandlerCount = 1;", StringComparison.Ordinal);
        generatedSource.ShouldContain("PipelineCount = 1;", StringComparison.Ordinal);
        generatedSource.ShouldContain("NotificationCount = 1;", StringComparison.Ordinal);
        generatedSource.ShouldContain("StreamRequestCount = 1;", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_call_graph_JSON_artifact_is_not_emitted_by_default()
    {
        // Arrange
        var source = TestSources.DemoHeader + TestSources.GetTourWithHandler;

        // Act
        var runResult = GeneratorTestHarness.RunGeneratorDriver(source);
        var hasCallGraphSource = runResult.Results.Single().GeneratedSources.Any(
            static source => string.Equals(source.HintName, GeneratedHintNames.CallGraph, StringComparison.Ordinal));

        // Assert
        hasCallGraphSource.ShouldBeFalse();
    }

    [Fact]
    public void Generate_call_graph_JSON_artifact_when_enabled()
    {
        // Arrange
        var source = TestSources.ModuleHeader
            + TestSources.CreateTourWithHandler
            + TestSources.CreateTourValidationBehavior
            + TestSources.TourCreatedParallelWithHandler
            + TestSources.StreamToursWithHandler;
        var options = ImmutableDictionary<string, string>.Empty.Add("sharedkernel_mediator_emit_call_graph_json", bool.TrueString);

        // Act
        var runResult = GeneratorTestHarness.RunGeneratorDriver(source, globalOptions: options);
        var generatedSource = GeneratorTestHarness.GetGeneratedSource(runResult, GeneratedHintNames.CallGraph);
        var json = GeneratorDiscoveryReportTestsHelpers.LoadGeneratedCallGraphJson(source, generatedSource);

        // Assert
        GeneratorSnapshotVerifier.Verify(json, extension: "json");
        json.ShouldContain("\"request\": \"global::Demo.CreateTour\"", StringComparison.Ordinal);
        json.ShouldContain("\"dispatch\": \"parallel\"", StringComparison.Ordinal);
        json.ShouldContain("\"request\": \"global::Demo.StreamTours\"", StringComparison.Ordinal);
    }

    [Fact]
    public void Call_graph_has_a_versioned_schema_and_stable_request_kinds()
    {
        // Arrange
        var command = TestSources.CreateTourWithHandler + TestSources.CreateTourValidationBehavior;
        var query = TestSources.GetTourWithHandler;
        const string otherKinds = """

            public sealed record DeleteTour(int Id) : ICommand;
            public sealed record LookupTour(int Id) : IRequest<string>;
            """;
        var first = TestSources.ModuleHeader + command + query + otherKinds;
        var reordered = TestSources.ModuleHeader + otherKinds + query + command;
        var options = ImmutableDictionary<string, string>.Empty.Add("sharedkernel_mediator_emit_call_graph_json", bool.TrueString);

        // Act
        var firstRun = GeneratorTestHarness.RunGeneratorDriver(first, globalOptions: options);
        var reorderedRun = GeneratorTestHarness.RunGeneratorDriver(reordered, globalOptions: options);
        var generated = GeneratorTestHarness.GetGeneratedSource(firstRun, GeneratedHintNames.CallGraph);
        var reorderedGenerated = GeneratorTestHarness.GetGeneratedSource(reorderedRun, GeneratedHintNames.CallGraph);
        var json = GeneratorDiscoveryReportTestsHelpers.LoadGeneratedCallGraphJson(first, generated);
        using var document = JsonDocument.Parse(json);

        // Assert
        reorderedGenerated.ShouldBe(generated);
        document.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        var kinds = document.RootElement.GetProperty("requests").EnumerateArray()
            .Select(static request => request.GetProperty("kind").GetString());
        kinds.ShouldBe(["command-with-response", "command", "query", "request"]);
    }

    [Theory]
    [InlineData("true", "false", true)]
    [InlineData("false", "true", false)]
    [InlineData("invalid", "true", true)]
    [InlineData("", "false", false)]
    public void Call_graph_accepts_the_build_property_with_an_analyzer_option_fallback(
        string buildValue, string analyzerValue, bool expected)
    {
        // Arrange
        var source = TestSources.DemoHeader + TestSources.GetTourWithHandler;
        var options = ImmutableDictionary<string, string>.Empty
            .Add("build_property.SharedKernelMediatorEmitCallGraphJson", buildValue)
            .Add("sharedkernel_mediator_emit_call_graph_json", analyzerValue);

        // Act
        var run = GeneratorTestHarness.RunGeneratorDriver(source, globalOptions: options);
        var emitted = run.Results.ShouldHaveSingleItem().GeneratedSources.Any(
            static output => string.Equals(output.HintName, GeneratedHintNames.CallGraph, StringComparison.Ordinal));

        // Assert
        emitted.ShouldBe(expected);
    }

    [Fact]
    public void Generate_discovery_report_repeated_runs_are_deterministic()
    {
        // Arrange
        var source = TestSources.DemoHeader + TestSources.GetTourWithHandler;

        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var firstRun = GeneratorTestHarness.RunGenerator(compilation);
        var secondRun = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        secondRun.ShouldBe(firstRun);
    }

    [Fact]
    public void Generate_discovery_report_marked_module_assembly_included()
    {
        // Arrange
        var moduleReference = GeneratorTestHarness.CreateMetadataReference(TestSources.ModuleAMarkedSource, "SharedKernel.Mediator.SourceGenerator.Tests.Unit.ModuleA");
        var source = TestSources.DemoHeader + TestSources.CreateTourWithHandler;
        // Act
        var generatedSource = GeneratorTestHarness.GenerateSource(source, additionalReferences: [moduleReference]);

        // Assert
        generatedSource.ShouldContain("RequestCount = 2;", StringComparison.Ordinal);
        generatedSource.ShouldContain("HandlerCount = 2;", StringComparison.Ordinal);
        generatedSource.ShouldContain("ModuleCount = 2;", StringComparison.Ordinal);
        generatedSource.ShouldContain("SharedKernel.Mediator.SourceGenerator.Tests.Unit.ModuleA | Primary=False | Marker=True", StringComparison.Ordinal);
        generatedSource.ShouldContain("global::ModuleA.SearchTours | Kind=Query", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_unmarked_module_assembly_ignored()
    {
        // Arrange
        var moduleReference = GeneratorTestHarness.CreateMetadataReference(TestSources.ModuleAUnmarkedSource, "SharedKernel.Mediator.SourceGenerator.Tests.Unit.ModuleA.Unmarked");
        var source = TestSources.DemoHeader + TestSources.CreateTourWithHandler;
        // Act
        var generatedSource = GeneratorTestHarness.GenerateSource(source, additionalReferences: [moduleReference]);

        // Assert
        generatedSource.ShouldContain("RequestCount = 1;", StringComparison.Ordinal);
        generatedSource.ShouldNotContain("SharedKernel.Mediator.SourceGenerator.Tests.Unit.ModuleA.Unmarked", StringComparison.Ordinal);
        generatedSource.ShouldNotContain("global::ModuleA.SearchTours", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_response_metadata_captured()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record TourRow(int Id, string Name);

            public sealed record Page<TItem>(IReadOnlyList<TItem> Items);

            public sealed record ListTours() : IQuery<Page<TourRow>>;

            public sealed class ListToursHandler : IQueryHandler<ListTours, Page<TourRow>>
            {
                public ValueTask<Page<TourRow>> Handle(ListTours request, CancellationToken ct) => ValueTask.FromResult(new Page<TourRow>([]));
            }
            """;
        // Act
        var generatedSource = GeneratorTestHarness.GenerateSource(source);

        // Assert
        generatedSource.ShouldContain("global::Demo.ListTours | Kind=Query", StringComparison.Ordinal);
        generatedSource.ShouldContain("Response=global::Demo.Page<global::Demo.TourRow>", StringComparison.Ordinal);
        generatedSource.ShouldContain("ResponseGenericDefinition=global::Demo.Page<TItem>", StringComparison.Ordinal);
        generatedSource.ShouldContain("ResponseTypeArguments=[global::Demo.TourRow]", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_result_like_wrapper_shape_captured()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record Result<TValue>(TValue Value, bool IsSuccess);

            public sealed record GetTour() : IQuery<Result<string>>;

            public sealed class GetTourHandler : IQueryHandler<GetTour, Result<string>>
            {
                public ValueTask<Result<string>> Handle(GetTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(new Result<string>("ok", true));
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generatedSource = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generatedSource.ShouldContain("Response=global::Demo.Result<string>", StringComparison.Ordinal);
        generatedSource.ShouldContain("ResponseGenericDefinition=global::Demo.Result<TValue>", StringComparison.Ordinal);
        generatedSource.ShouldContain("ResponseTypeArguments=[string]", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_without_mediator_references_returns_empty_model()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class PlainType
            {
            }
            """;
        // Act
        var generatedSource = GeneratorTestHarness.GenerateSource(source, includeMediatorReference: false);

        // Assert
        generatedSource.ShouldContain("RequestCount = 0;", StringComparison.Ordinal);
        generatedSource.ShouldContain("HandlerCount = 0;", StringComparison.Ordinal);
        generatedSource.ShouldContain("PipelineCount = 0;", StringComparison.Ordinal);
        generatedSource.ShouldContain("NotificationCount = 0;", StringComparison.Ordinal);
        generatedSource.ShouldContain("StreamRequestCount = 0;", StringComparison.Ordinal);
        generatedSource.ShouldContain("public static string[] Modules", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_nested_plain_request_discovered()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed class Container
            {
                public sealed record LookupTour(int Id) : IRequest<string>;

                public sealed class LookupTourHandler : IRequestHandler<LookupTour, string>
                {
                    public ValueTask<string> Handle(LookupTour request, CancellationToken ct) => ValueTask.FromResult("tour");
                }

                [PipelineOrder(PipelineStage.Validation, Order = 20)]
                public sealed class LookupTourValidationBehavior : IPipelineBehavior<LookupTour, string>
                {
                    public ValueTask<string> Handle(LookupTour request, RequestHandlerContinuation<string> next, CancellationToken ct) => next();
                }
            }
            """;
        // Act
        var generatedSource = GeneratorTestHarness.GenerateSource(source);

        // Assert
        generatedSource.ShouldContain("global::Demo.Container.LookupTour | Kind=Request", StringComparison.Ordinal);
        generatedSource.ShouldContain("global::Demo.Container.LookupTourHandler(Request,Public,Handle)", StringComparison.Ordinal);
        generatedSource.ShouldContain("Order=20", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_command_without_response_uses_unit()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record DeleteTour(int Id) : ICommand;

            public sealed class DeleteTourHandler : ICommandHandler<DeleteTour>
            {
                public ValueTask<Unit> Handle(DeleteTour request, CancellationToken ct) => ValueTask.FromResult(Unit.Value);
            }
            """;
        // Act
        var generatedSource = GeneratorTestHarness.GenerateSource(source);

        // Assert
        generatedSource.ShouldContain("global::Demo.DeleteTour | Kind=Command | Response=global::SharedKernel.Mediator.Unit", StringComparison.Ordinal);
        generatedSource.ShouldContain("global::Demo.DeleteTourHandler(Command,Public,Handle)", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_abstract_and_interface_shapes_are_ignored()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public abstract record AbstractRequest(int Id) : ICommand<int>;

            public abstract class AbstractRequestHandler : ICommandHandler<AbstractRequest, int>
            {
                public abstract ValueTask<int> Handle(AbstractRequest request, CancellationToken ct);
            }

            public sealed record Publishable(int Id) : INotification;

            public interface INotificationShape : INotification
            {
            }

            public abstract class AbstractNotificationHandler : INotificationHandler<Publishable>
            {
                public abstract ValueTask Handle(Publishable notification, CancellationToken ct);
            }

            public sealed class PublishableHandler : INotificationHandler<Publishable>
            {
                public ValueTask Handle(Publishable notification, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public sealed record StreamTours() : IStreamRequest<string>;

            public abstract class AbstractStreamToursHandler : IStreamRequestHandler<StreamTours, string>
            {
                public abstract IAsyncEnumerable<string> Handle(StreamTours request, CancellationToken ct);
            }

            public sealed class StreamToursHandler : IStreamRequestHandler<StreamTours, string>
            {
                public async IAsyncEnumerable<string> Handle(StreamTours request, CancellationToken ct)
                {
                    yield return "tour";
                    await Task.CompletedTask;
                }
            }

            public abstract class AbstractPipeline : IPipelineBehavior<AbstractRequest, int>
            {
                public abstract ValueTask<int> Handle(AbstractRequest request, RequestHandlerContinuation<int> next, CancellationToken ct);
            }
            """;
        // Act
        var generatedSource = GeneratorTestHarness.GenerateSource(source);

        // Assert
        generatedSource.ShouldContain("NotificationCount = 1;", StringComparison.Ordinal);
        generatedSource.ShouldContain("StreamRequestCount = 1;", StringComparison.Ordinal);
        generatedSource.ShouldContain("global::Demo.PublishableHandler(Public,Handle)", StringComparison.Ordinal);
        generatedSource.ShouldNotContain("AbstractRequest |", StringComparison.Ordinal);
        generatedSource.ShouldNotContain("AbstractRequestHandler", StringComparison.Ordinal);
        generatedSource.ShouldNotContain("AbstractNotificationHandler", StringComparison.Ordinal);
        generatedSource.ShouldNotContain("AbstractStreamToursHandler", StringComparison.Ordinal);
        generatedSource.ShouldNotContain("AbstractPipeline", StringComparison.Ordinal);
        generatedSource.ShouldNotContain("global::Demo.INotificationShape", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_pipeline_and_handler_order_is_deterministic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record CreateTour(string Name) : ICommand<int>;

            public sealed class ZedCreateTourHandler : ICommandHandler<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, CancellationToken ct) => ValueTask.FromResult(1);
            }

            public sealed class AlphaCreateTourHandler : ICommandHandler<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, CancellationToken ct) => ValueTask.FromResult(2);
            }

            [PipelineOrder(PipelineStage.Transaction, Order = 10)]
            public sealed class TransactionBehavior : IPipelineBehavior<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }

            [PipelineOrder(PipelineStage.Validation, Order = 30)]
            public sealed class ValidationLateBehavior : IPipelineBehavior<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }

            [PipelineOrder(PipelineStage.Validation, Order = 5)]
            public sealed class ValidationEarlyBehavior : IPipelineBehavior<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generatedSource = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        GeneratorDiscoveryReportTestsHelpers.AssertOrdered(
            generatedSource,
            "global::Demo.AlphaCreateTourHandler(CommandWithResponse,Public,Handle)",
            "global::Demo.ZedCreateTourHandler(CommandWithResponse,Public,Handle)");
        GeneratorDiscoveryReportTestsHelpers.AssertOrdered(
            generatedSource,
            "global::Demo.ValidationEarlyBehavior(Stage=-1000,Order=5,Applicability=Closed,OpenGeneric=<none>)",
            "global::Demo.ValidationLateBehavior(Stage=-1000,Order=30,Applicability=Closed,OpenGeneric=<none>)",
            "global::Demo.TransactionBehavior(Stage=-400,Order=10,Applicability=Closed,OpenGeneric=<none>)");
    }

    [Fact]
    public void Generate_discovery_report_open_generic_pipeline_is_bound_to_request_response_pair()
    {
        // Arrange
        const string source = TestSources.DemoHeader + TestSources.CreateTourWithHandler + """
            [PipelineOrder(PipelineStage.Validation, Order = 10)]
            public sealed class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IRequest<TResponse>
            {
                public ValueTask<TResponse> Handle(TRequest request, RequestHandlerContinuation<TResponse> next, CancellationToken ct) => next();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generatedSource = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generatedSource.ShouldContain("global::Demo.ValidationBehavior<global::Demo.CreateTour, int>(Stage=-1000,Order=10,Applicability=OpenGeneric,OpenGeneric=global::Demo.ValidationBehavior<TRequest, TResponse>)", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_pipeline_duplicate_order_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + TestSources.CreateTourWithHandler + """
            [PipelineOrder(PipelineStage.Validation, Order = 10)]
            public sealed class ValidationA : IPipelineBehavior<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }

            [PipelineOrder(PipelineStage.Validation, Order = 10)]
            public sealed class ValidationB : IPipelineBehavior<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.DuplicatePipelineOrder
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.CreateTour", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_pipeline_never_applies_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public abstract record AbstractCreateTour(string Name) : ICommand<int>;

            public sealed class ValidationBehavior : IPipelineBehavior<AbstractCreateTour, int>
            {
                public ValueTask<int> Handle(AbstractCreateTour request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.NeverAppliesPipeline
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.ValidationBehavior", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_pipeline_invalid_generic_arity_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + TestSources.CreateTourWithHandler + """
            public sealed class ValidationBehavior<TRequest> : IPipelineBehavior<TRequest, int>
                where TRequest : IRequest<int>
            {
                public ValueTask<int> Handle(TRequest request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.InvalidPipelineGenericArity
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.ValidationBehavior<TRequest>", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_pipeline_unbound_constraints_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + TestSources.CreateTourWithHandler + """
            public sealed class QueryOnlyBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IQuery<TResponse>
            {
                public ValueTask<TResponse> Handle(TRequest request, RequestHandlerContinuation<TResponse> next, CancellationToken ct) => next();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.UnboundPipelineConstraints
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.QueryOnlyBehavior<TRequest, TResponse>", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_notification_handlers_without_explicit_order_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record TourCreated(int Id) : INotification;

            public sealed class HandlerA : INotificationHandler<TourCreated>
            {
                public ValueTask Handle(TourCreated notification, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public sealed class HandlerB : INotificationHandler<TourCreated>
            {
                public ValueTask Handle(TourCreated notification, CancellationToken ct) => ValueTask.CompletedTask;
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.NotificationHandlersRequireExplicitOrder
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.TourCreated", StringComparison.Ordinal)
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.HandlerA", StringComparison.Ordinal));
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.NotificationHandlersRequireExplicitOrder
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.HandlerB", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_duplicate_notification_order_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record TourCreated(int Id) : INotification;

            [NotificationOrder(10)]
            public sealed class HandlerA : INotificationHandler<TourCreated>
            {
                public ValueTask Handle(TourCreated notification, CancellationToken ct) => ValueTask.CompletedTask;
            }

            [NotificationOrder(10)]
            public sealed class HandlerB : INotificationHandler<TourCreated>
            {
                public ValueTask Handle(TourCreated notification, CancellationToken ct) => ValueTask.CompletedTask;
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.DuplicateNotificationHandlerOrder
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.TourCreated", StringComparison.Ordinal)
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("10", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_request_with_no_handler_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record MissingTour(int Id) : IQuery<string>;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var runResult = GeneratorTestHarness.RunGeneratorDriver(compilation);
        var diagnostics = runResult.Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MissingHandler
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.MissingTour", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_request_with_multiple_handlers_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record LookupTour(string Code) : IQuery<string>;

            public sealed class LookupTourHandlerOne : IQueryHandler<LookupTour, string>
            {
                public ValueTask<string> Handle(LookupTour request, CancellationToken ct) => ValueTask.FromResult("one");
            }

            public sealed class LookupTourHandlerTwo : IQueryHandler<LookupTour, string>
            {
                public ValueTask<string> Handle(LookupTour request, CancellationToken ct) => ValueTask.FromResult("two");
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var runResult = GeneratorTestHarness.RunGeneratorDriver(compilation);
        var diagnostics = runResult.Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MultipleHandlers
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.LookupTour", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_unmarked_module_object_dispatch_coverage_diagnostic()
    {
        // Arrange
        var moduleReference = GeneratorTestHarness.CreateMetadataReference(TestSources.ModuleAUnmarkedSource, "SharedKernel.Mediator.SourceGenerator.Tests.Unit.ModuleA.Unmarked");
        var source = TestSources.DemoHeader + TestSources.CreateTourWithHandler;
        var compilation = GeneratorTestHarness.CreateCompilation(source, additionalReferences: [moduleReference]);

        // Act
        var runResult = GeneratorTestHarness.RunGeneratorDriver(compilation);
        var diagnostics = runResult.Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.UnprovenObjectDispatchCoverage
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains(
                                     "SharedKernel.Mediator.SourceGenerator.Tests.Unit.ModuleA.Unmarked",
                                     StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_explicit_interface_handler_invalid_signature_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record LookupTour(string Code) : IQuery<string>;

            public sealed class ExplicitLookupTourHandler : IQueryHandler<LookupTour, string>
            {
                ValueTask<string> IQueryHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Code);
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var (generatedSource, diagnostics) = GeneratorTestHarness.RunAndGetResult(
            compilation,
            GeneratedHintNames.DependencyInjection);

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.InvalidHandlerSignature
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.ExplicitLookupTourHandler", StringComparison.Ordinal));
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MissingHandler
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.LookupTour", StringComparison.Ordinal));
        generatedSource.ShouldNotContain("services.AddScoped<global::Demo.ExplicitLookupTourHandler>();", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_explicit_interface_stream_handler_invalid_signature_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record StreamTours() : IStreamRequest<string>;

            public sealed class ExplicitStreamToursHandler : IStreamRequestHandler<StreamTours, string>
            {
                IAsyncEnumerable<string> IStreamRequestHandler<StreamTours, string>.Handle(StreamTours request, CancellationToken ct)
                {
                    yield return request.ToString();
                }
            }

            [PipelineOrder(PipelineStage.Validation, Order = 5)]
            public sealed class ValidationBehavior : IStreamPipelineBehavior<StreamTours, string>
            {
                public IAsyncEnumerable<string> Handle(
                    StreamTours request,
                    StreamHandlerContinuation<string> next,
                    CancellationToken ct) => next();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var runResult = GeneratorTestHarness.RunGeneratorDriver(compilation);
        var diagnostics = runResult.Results.Single().Diagnostics;
        var dependencyInjection = GeneratorTestHarness.GetGeneratedSource(
            runResult,
            GeneratedHintNames.DependencyInjection);
        var appMediator = GeneratorTestHarness.GetGeneratedSource(
            runResult,
            GeneratedHintNames.AppMediator);
        var generatedPipelines = GeneratorTestHarness.GetGeneratedSource(
            runResult,
            GeneratedHintNames.GeneratedPipelines);

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.InvalidHandlerSignature
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.ExplicitStreamToursHandler", StringComparison.Ordinal));
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MissingHandler
            && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.StreamTours", StringComparison.Ordinal));
        dependencyInjection.ShouldNotContain("services.AddScoped<global::Demo.ExplicitStreamToursHandler>();", StringComparison.Ordinal);
        appMediator.ShouldNotContain("ExplicitStreamToursHandler", StringComparison.Ordinal);
        generatedPipelines.ShouldNotContain("InvokeStream_0000", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_stream_handler_wrong_return_type_invalid_signature_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record StreamTours() : IStreamRequest<string>;

            public sealed class WrongReturnStreamToursHandler : IStreamRequestHandler<StreamTours, string>
            {
                public Task<IAsyncEnumerable<string>> Handle(StreamTours request, CancellationToken ct)
                    => Task.FromResult(AsyncEnumerable.Empty<string>());
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var (generatedSource, diagnostics) = GeneratorTestHarness.RunAndGetResult(
            compilation,
            GeneratedHintNames.DependencyInjection);

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.InvalidHandlerSignature
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.WrongReturnStreamToursHandler", StringComparison.Ordinal));
        generatedSource.ShouldNotContain("services.AddScoped<global::Demo.WrongReturnStreamToursHandler>();", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_discovery_report_stream_handler_missing_CancellationToken_invalid_signature_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record StreamTours() : IStreamRequest<string>;

            public sealed class NoCancellationStreamToursHandler : IStreamRequestHandler<StreamTours, string>
            {
                public IAsyncEnumerable<string> Handle(StreamTours request)
                {
                    yield return request.ToString();
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var (generatedSource, diagnostics) = GeneratorTestHarness.RunAndGetResult(
            compilation,
            GeneratedHintNames.DependencyInjection);

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.InvalidHandlerSignature
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.NoCancellationStreamToursHandler", StringComparison.Ordinal));
        generatedSource.ShouldNotContain("services.AddScoped<global::Demo.NoCancellationStreamToursHandler>();", StringComparison.Ordinal);
    }

    [Fact]
    public void Snapshot_missing_handler_diagnostic_message()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record MissingTour(int Id) : IQuery<string>;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;
        var diagnostic = diagnostics.ShouldHaveSingleItem(static d => d.Id == MediatorDiagnosticIds.MissingHandler);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);

        // Assert
        GeneratorSnapshotVerifier.Verify(message, extension: "txt");
    }

    [Fact]
    public void Snapshot_duplicate_pipeline_order_diagnostic_message()
    {
        // Arrange
        const string source = TestSources.DemoHeader + TestSources.CreateTourWithHandler + """
            [PipelineOrder(PipelineStage.Validation, Order = 10)]
            public sealed class ValidationA : IPipelineBehavior<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }

            [PipelineOrder(PipelineStage.Validation, Order = 10)]
            public sealed class ValidationB : IPipelineBehavior<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;
        var diagnostic = diagnostics.First(static d => d.Id == MediatorDiagnosticIds.DuplicatePipelineOrder);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);

        // Assert
        diagnostics.ShouldContain(static d => d.Id == MediatorDiagnosticIds.DuplicatePipelineOrder);
        GeneratorSnapshotVerifier.Verify(message, extension: "txt");
    }

    [Fact]
    public void Generate_discovery_report_stream_request_with_no_handler_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record MissingStreamTour(int Count) : IStreamRequest<string>;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MissingHandler
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.MissingStreamTour", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_stream_request_with_multiple_handlers_diagnostic()
    {
        // Arrange
        const string source = TestSources.DemoHeader + """
            public sealed record StreamTours(int Count) : IStreamRequest<string>;

            public sealed class StreamToursHandlerOne : IStreamRequestHandler<StreamTours, string>
            {
                public async IAsyncEnumerable<string> Handle(StreamTours request, [global::System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
                {
                    await Task.Yield();
                    yield return "one";
                }
            }

            public sealed class StreamToursHandlerTwo : IStreamRequestHandler<StreamTours, string>
            {
                public async IAsyncEnumerable<string> Handle(StreamTours request, [global::System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
                {
                    await Task.Yield();
                    yield return "two";
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var diagnostics = GeneratorTestHarness.RunGeneratorDriver(compilation).Results.Single().Diagnostics;

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MultipleHandlers
                                 && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains("global::Demo.StreamTours", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_discovery_report_request_is_value_type_describes_the_request_not_the_response()
    {
        // Arrange
        var source = TestSources.ModuleHeader
            + """
            public readonly record struct Pair(int Id) : IRequest<Wrapped>;
            public sealed record Boxed(int Id) : IRequest<Wrapped>;
            public readonly record struct Wrapped(int Value);

            public sealed class PairHandler : IRequestHandler<Pair, Wrapped>
            {
                public ValueTask<Wrapped> Handle(Pair request, CancellationToken ct) => ValueTask.FromResult(new Wrapped(1));
            }

            public sealed class BoxedHandler : IRequestHandler<Boxed, Wrapped>
            {
                public ValueTask<Wrapped> Handle(Boxed request, CancellationToken ct) => ValueTask.FromResult(new Wrapped(2));
            }
            """;

        // Act
        var report = GeneratorTestHarness.GenerateSource(source);

        // Assert
        var pairLine = report.Split('\n').Where(static line => line.Contains("global::Demo.Pair |", StringComparison.Ordinal)).ShouldHaveSingleItem();
        var boxedLine = report.Split('\n').Where(static line => line.Contains("global::Demo.Boxed |", StringComparison.Ordinal)).ShouldHaveSingleItem();
        pairLine.ShouldContain("RequestIsValueType=True", StringComparison.Ordinal);
        boxedLine.ShouldContain("RequestIsValueType=False", StringComparison.Ordinal);
        boxedLine.ShouldContain("Response=global::Demo.Wrapped", StringComparison.Ordinal);
    }
}
