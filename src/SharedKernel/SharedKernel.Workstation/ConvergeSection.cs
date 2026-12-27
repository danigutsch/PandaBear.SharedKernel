using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>A declared section in a run of all sections. It creates its step when it is observed, so that what stops the creation blocks only this section.</summary>
/// <param name="name">The name of the step.</param>
/// <param name="create">Creates the step.</param>
internal sealed class ConvergeSection(string name, Func<IConvergenceStep> create) : IConvergenceStep
{
    private IConvergenceStep? _step;

    /// <inheritdoc />
    public string Name => name;

    /// <inheritdoc />
    public IReadOnlyList<string> Requires { get; init; } = [];

    /// <inheritdoc />
    public bool ChangesAreIndependent => _step?.ChangesAreIndependent ?? false;

    /// <summary>Gets the only kind of host that has what the section changes, or <see langword="null"/>.</summary>
    public string? Platform { get; init; }

    /// <summary>Gets whether a change of the section may run with administrator rights.</summary>
    public bool MayElevate { get; init; }

    /// <summary>Gets what runs before each observation, and blocks the section when it fails.</summary>
    public Func<CancellationToken, Task> Prepare { get; init; } = static _ => Task.CompletedTask;

    /// <summary>Returns the section without the requirements that do not take part in the run.</summary>
    public ConvergeSection Among(IReadOnlyCollection<string> names) => new(name, create)
    {
        Requires = [.. Requires.Where(names.Contains)],
        Platform = Platform,
        MayElevate = MayElevate,
        Prepare = Prepare,
    };

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        await Prepare(cancellationToken).ConfigureAwait(false);
        _step ??= create();
        return await _step.Observe(cancellationToken).ConfigureAwait(false);
    }).ConfigureAwait(false);
}
