namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Gives the router rules and models that a test can change, and remembers what it reports.</summary>
internal sealed class FixedModelSource(params ModelCandidate[] candidates) : IModelSource
{
    /// <summary>Gets or sets the rules.</summary>
    internal ModelMode Mode { get; set; } = TestProviders.Anything;

    /// <summary>Gets or sets the models that the source knows to be unusable.</summary>
    internal IReadOnlyList<ModelRejection> Rejections { get; set; } = [];

    /// <summary>Gets what the router reported.</summary>
    internal List<ModelRejection> Reports { get; } = [];

    /// <inheritdoc />
    public ValueTask<ModelSetup> Read(CancellationToken ct) => ValueTask.FromResult(new ModelSetup(Mode, candidates) { Rejections = Rejections });

    /// <inheritdoc />
    public ValueTask Report(ModelRejection rejection, CancellationToken ct)
    {
        Reports.Add(rejection);
        return ValueTask.CompletedTask;
    }
}
