using SharedKernel.Testing;

namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Tests that a sealed behavior derived from a package behavior keeps its pipeline position and constraint in the generated mediator.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.DispatchCapability)]
public sealed class GeneratorInheritedBehaviorTests
{
    private const string Source = """
        using SharedKernel.Mediator;
        using System.Collections.Generic;

        [assembly: MediatorModule]

        namespace Demo;

        public static class TraceLog
        {
            public static List<string> Entries { get; } = [];
        }

        public sealed record CreateTour(string Name) : ICommand<int>;

        public sealed record LookupTour(string Name) : IQuery<int>;

        public sealed class CreateTourHandler : ICommandHandler<CreateTour, int>
        {
            public ValueTask<int> Handle(CreateTour request, CancellationToken ct)
            {
                TraceLog.Entries.Add("create-handler");
                return ValueTask.FromResult(42);
            }
        }

        public sealed class LookupTourHandler : IQueryHandler<LookupTour, int>
        {
            public ValueTask<int> Handle(LookupTour request, CancellationToken ct)
            {
                TraceLog.Entries.Add("lookup-handler");
                return ValueTask.FromResult(7);
            }
        }

        [PipelineOrder(PipelineStage.Validation, Order = 0)]
        public sealed class StopCancelledCommands<TRequest, TResponse> : CancellationGuardBehavior<TRequest, TResponse>
            where TRequest : ICommand<TResponse>;

        [PipelineOrder(PipelineStage.Validation, Order = 10)]
        public sealed class TraceBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
            where TRequest : IRequest<TResponse>
        {
            public async ValueTask<TResponse> Handle(TRequest request, RequestHandlerContinuation<TResponse> next, CancellationToken ct)
            {
                TraceLog.Entries.Add("trace");
                return await next();
            }
        }
        """;

    [Fact]
    public async Task A_cancelled_command_stops_in_the_derived_guard_before_any_later_behavior_or_the_handler()
    {
        // Arrange
        using var runtime = GeneratedMediatorRuntimeContext.Create(Source);
        runtime.ClearTraceEntries();
        var request = runtime.CreateInstance<IRequest<int>>("Demo.CreateTour", "Serra");
        var mediator = InheritedBehaviorMediator.Create(runtime);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Func<Task> send = async () => await mediator.Send(request, cancellation.Token);

        // Act
        await send.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        runtime.ReadTraceEntries().ShouldBeEmpty("the guard runs first, so neither the trace behavior nor the handler starts");
    }

    [Fact]
    public async Task A_live_command_runs_the_guard_then_the_later_behavior_then_the_handler()
    {
        // Arrange
        using var runtime = GeneratedMediatorRuntimeContext.Create(Source);
        runtime.ClearTraceEntries();
        var request = runtime.CreateInstance<IRequest<int>>("Demo.CreateTour", "Serra");
        var mediator = InheritedBehaviorMediator.Create(runtime);

        // Act
        var response = await mediator.Send(request, TestContext.Current.CancellationToken);

        // Assert
        response.ShouldBe(42);
        runtime.ReadTraceEntries().ShouldBe(["trace", "create-handler"]);
    }

    [Fact]
    public async Task The_narrowed_constraint_keeps_the_guard_off_queries()
    {
        // Arrange
        using var runtime = GeneratedMediatorRuntimeContext.Create(Source);
        runtime.ClearTraceEntries();
        var request = runtime.CreateInstance<IRequest<int>>("Demo.LookupTour", "Serra");
        var mediator = InheritedBehaviorMediator.Create(runtime);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var response = await mediator.Send(request, cancellation.Token);

        // Assert
        response.ShouldBe(7);
        runtime.ReadTraceEntries().ShouldBe(["trace", "lookup-handler"], "a query is not a command, so the derived guard does not apply");
    }
}
