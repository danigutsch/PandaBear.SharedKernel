using System.Diagnostics;

namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>A generated mediator whose activities are captured under the trace of this scenario only.</summary>
internal sealed class MediatorTelemetryScenario : IDisposable
{
    private readonly Activity root;
    private readonly ActivityListener listener;

    private MediatorTelemetryScenario(string source)
    {
        root = new Activity("test-root");
        root.Start();
        listener = GeneratorTelemetryBehaviorTestsHelpers.CreateCapturingListener(Stopped, root.TraceId);
        Runtime = GeneratedMediatorRuntimeContext.Create(source);
    }

    /// <summary>Gets the compiled and loaded test source with its generated mediator.</summary>
    public GeneratedMediatorRuntimeContext Runtime { get; }

    /// <summary>Gets the mediator activities stopped so far.</summary>
    public List<Activity> Stopped { get; } = [];

    /// <summary>Starts capturing and compiles the source.</summary>
    /// <param name="source">The requests and handlers to generate a mediator for.</param>
    public static MediatorTelemetryScenario Create(string source) => new(source);

    /// <inheritdoc />
    public void Dispose()
    {
        Runtime.Dispose();
        listener.Dispose();
        root.Dispose();
    }
}
