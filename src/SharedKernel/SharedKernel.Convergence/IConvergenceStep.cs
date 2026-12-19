namespace SharedKernel.Convergence;

/// <summary>One ordered part of a convergence run. A step only observes; each change it plans carries its own apply action.</summary>
public interface IConvergenceStep
{
    /// <summary>Gets the step's name, unique within a run.</summary>
    string Name { get; }

    /// <summary>Reads current state without changing anything and returns what the step needs.</summary>
    /// <param name="cancellationToken">Cancels the observation.</param>
    /// <returns>The observation.</returns>
    Task<StepObservation> Observe(CancellationToken cancellationToken);
}
