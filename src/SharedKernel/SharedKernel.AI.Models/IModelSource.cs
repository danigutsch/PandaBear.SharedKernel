namespace SharedKernel.AI.Models;

/// <summary>Gives the router its rules and models, and hears about trouble with them.</summary>
public interface IModelSource
{
    /// <summary>Reads the rules and the chosen models. The router asks before every request, so a change holds at once.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The rules and the chosen models.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    ValueTask<ModelSetup> Read(CancellationToken ct);

    /// <summary>
    /// Takes note that a request to a model failed, or that a model cost money although it should not.
    /// After <see cref="ModelProblem.Charged"/> the source should stop offering the provider; the router forgets it on a restart.
    /// </summary>
    /// <param name="rejection">What went wrong.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>A task that ends when it is noted.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    ValueTask Report(ModelRejection rejection, CancellationToken ct);
}
