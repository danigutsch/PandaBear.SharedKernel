namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>Runs the tests that listen to the process-wide mediator activity source one after another, so no test records another's span.</summary>
[CollectionDefinition(Name)]
public sealed class MediatorActivityGroup
{
    /// <summary>The collection name.</summary>
    public const string Name = "Mediator activity source";
}
