namespace SharedKernel.Convergence;

/// <summary>One ordered part of a convergence run. A step only observes; each change it plans carries its own apply action.</summary>
public interface IConvergenceStep
{
    /// <summary>Gets the step's name, unique within a run.</summary>
    string Name { get; }

    /// <summary>
    /// Gets the names of the earlier steps this step needs. <see langword="null"/>, the default, means the step before it; an empty list
    /// means the step is independent. A step is not observed while a step it needs has not ended satisfied.
    /// </summary>
    IReadOnlyList<string>? Requires => null;

    /// <summary>Gets a value indicating whether a failed change leaves the step's other changes free to run. The default is <see langword="false"/>: the first failure stops the step.</summary>
    bool ChangesAreIndependent => false;

    /// <summary>Reads current state without changing anything and returns what the step needs.</summary>
    /// <param name="cancellationToken">Cancels the observation.</param>
    /// <returns>The observation.</returns>
    Task<StepObservation> Observe(CancellationToken cancellationToken);
}
