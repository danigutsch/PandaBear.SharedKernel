namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Instantiates the generated mediator of the inherited behavior scenario with its handlers and behaviors.</summary>
internal static class InheritedBehaviorMediator
{
    /// <summary>Creates the mediator from the compiled scenario types.</summary>
    /// <param name="runtime">The compiled scenario.</param>
    public static IMediator Create(GeneratedMediatorRuntimeContext runtime)
    {
        var create = runtime.GetRequiredType("Demo.CreateTour");
        var lookup = runtime.GetRequiredType("Demo.LookupTour");

        return runtime.CreateMediator(
            runtime.CreateInstance("Demo.CreateTourHandler"),
            runtime.CreateInstance("Demo.LookupTourHandler"),
            runtime.CreateGenericInstance("Demo.StopCancelledCommands`2", [create, typeof(int)]),
            runtime.CreateGenericInstance("Demo.TraceBehavior`2", [create, typeof(int)]),
            runtime.CreateGenericInstance("Demo.TraceBehavior`2", [lookup, typeof(int)]));
    }
}
