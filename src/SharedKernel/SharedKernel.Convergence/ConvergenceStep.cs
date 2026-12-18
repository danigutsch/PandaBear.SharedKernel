namespace SharedKernel.Convergence;

/// <summary>Builds convergence steps from delegates.</summary>
public static class ConvergenceStep
{
    /// <summary>Creates a step whose observation is the given delegate.</summary>
    /// <param name="name">The step's name, unique within a run.</param>
    /// <param name="observe">Reads current state without changing anything.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is null or blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="observe"/> is <see langword="null"/>.</exception>
    public static IConvergenceStep From(string name, Func<CancellationToken, Task<StepObservation>> observe)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(observe);
        return new DelegateStep(name, observe);
    }

    private sealed class DelegateStep(string name, Func<CancellationToken, Task<StepObservation>> observe) : IConvergenceStep
    {
        public string Name { get; } = name;

        public async Task<StepObservation> Observe(CancellationToken cancellationToken) =>
            await observe(cancellationToken).ConfigureAwait(false);
    }
}
