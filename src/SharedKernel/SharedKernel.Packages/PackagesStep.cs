using SharedKernel.Convergence;

namespace SharedKernel.Packages;

/// <summary>
/// The step <c>packages</c> of a convergence run: it brings the host to the whole declaration of a <see cref="PackageSetup"/>. A failed change
/// does not stop the others. It needs the step <c>externals</c> before it.
/// </summary>
public sealed class PackagesStep : IConvergenceStep
{
    private readonly PackageSetup _setup;
    private readonly bool _allowElevation;

    /// <summary>Creates the step.</summary>
    /// <param name="setup">The setup of the host.</param>
    /// <param name="allowElevation">
    /// Whether the changes that need it may run through <c>sudo</c>. The run must authorize them too: a run that
    /// denies them starts no <c>sudo</c>. The setup makes <c>sudo</c> forget its
    /// credentials before it starts a program of the account.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="setup"/> is <see langword="null"/>.</exception>
    public PackagesStep(PackageSetup setup, bool allowElevation)
    {
        ArgumentNullException.ThrowIfNull(setup);
        _setup = setup;
        _allowElevation = allowElevation;
    }

    /// <inheritdoc />
    public string Name => "packages";

    /// <inheritdoc />
    public IReadOnlyList<string> Requires => ["externals"];

    /// <inheritdoc />
    public bool ChangesAreIndependent => true;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken)
    {
        // WHY: The plan starts programs of the account, and an earlier apply can have left credentials that sudo did not forget.
        var ended = await _setup.EndElevation(cancellationToken).ConfigureAwait(false);
        if (ended.IsFailure)
        {
            return StepObservation.Blocked(ended.ErrorDetails.Detail);
        }

        PackageSetupPlan plan;
        try
        {
            // WHY: A step reports changes and problems only, and reading the upgrades can update Homebrew.
            plan = await _setup.Plan(HomebrewUpgradeCheck.Skip, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return StepObservation.Blocked(exception.Message);
        }

        var problems = PackageStepText.Problems(plan);
        return plan.PendingCount switch
        {
            > 0 => StepObservation.Changes(Changes(plan, problems)),
            _ when problems.Length > 0 => StepObservation.Blocked(string.Join('\n', problems)),
            _ => StepObservation.Satisfied(),
        };
    }

    /// <summary>
    /// Returns every pending change in the order of the phases, and then each problem, because a pending change, such as the installation of a
    /// package manager, can solve it.
    /// </summary>
    private PlannedChange[] Changes(PackageSetupPlan plan, string[] problems)
    {
        var pending = PackageStepText.Pending(plan);
        PackageStepRun run = new(
            async (mayElevate, cancellationToken) => await _setup.Apply(mayElevate, HomebrewUpgradeCheck.Skip, cancellationToken).ConfigureAwait(false),
            [.. pending.Select(static change => change.Description)]);
        return
        [
            .. pending.Select(change => new PlannedChange(
                change.Description,
                change.Privilege,
                async cancellationToken => await run.Change(
                    change.Description, _allowElevation && change.Privilege == ChangePrivilege.Elevated, cancellationToken).ConfigureAwait(false))),
            .. problems.Select(problem => new PlannedChange(
                $"read again what is not known yet: {problem}",
                ChangePrivilege.Unprivileged,
                async cancellationToken => await run.Problem(problem, cancellationToken).ConfigureAwait(false))),
        ];
    }
}
