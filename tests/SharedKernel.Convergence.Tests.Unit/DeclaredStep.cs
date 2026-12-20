namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>A step that declares what it requires and whether its changes are independent.</summary>
internal sealed class DeclaredStep(
    string name, Func<CancellationToken, Task<StepObservation>> observe, IReadOnlyList<string>? requires, bool changesAreIndependent = false)
    : IConvergenceStep
{
    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public IReadOnlyList<string>? Requires { get; } = requires;

    /// <inheritdoc />
    public bool ChangesAreIndependent { get; } = changesAreIndependent;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) =>
        await observe(cancellationToken).ConfigureAwait(false);
}
