using SharedKernel.Results;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A step of the caller that installs programs, one for each change.</summary>
/// <param name="name">The name of the step.</param>
/// <param name="requires">The steps that it needs, or <see langword="null"/>.</param>
/// <param name="changes">The changes. One whose name starts with <c>broken</c> fails.</param>
internal sealed class FakePackageStep(string name, string[]? requires, params string[] changes) : IConvergenceStep
{
    private readonly HashSet<string> _done = [];

    /// <inheritdoc />
    public string Name => name;

    /// <inheritdoc />
    public IReadOnlyList<string>? Requires => requires;

    /// <inheritdoc />
    public bool ChangesAreIndependent => true;

    /// <summary>Gets or sets what happens when the step is observed.</summary>
    public Action Observing { get; set; } = static () => { };

    /// <summary>Gets the applied changes.</summary>
    public IReadOnlyCollection<string> Done => _done;

    /// <inheritdoc />
    public Task<StepObservation> Observe(CancellationToken cancellationToken)
    {
        Observing();
        PlannedChange[] pending =
        [
            .. changes.Where(change => !_done.Contains(change)).Select(change => new PlannedChange(change, ChangePrivilege.Unprivileged, _ =>
            {
                if (change.StartsWith("broken", StringComparison.Ordinal))
                {
                    return Task.FromResult(Result.Error("refused"));
                }

                _done.Add(change);
                return Task.FromResult(Result.Ok());
            })),
        ];
        return Task.FromResult(pending.Length == 0 ? StepObservation.Satisfied() : StepObservation.Changes(pending));
    }
}
