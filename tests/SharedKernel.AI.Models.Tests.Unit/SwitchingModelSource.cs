namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Uses another source from the second read on.</summary>
internal sealed class SwitchingModelSource(IModelSource before, IModelSource after) : IModelSource
{
    private int _reads;

    /// <inheritdoc />
    public async ValueTask<ModelSetup> Read(CancellationToken ct) => await (_reads++ == 0 ? before : after).Read(ct);

    /// <inheritdoc />
    public async ValueTask Report(ModelRejection rejection, CancellationToken ct) => await before.Report(rejection, ct);
}
