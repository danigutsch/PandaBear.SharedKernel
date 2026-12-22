using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;
using SharedKernel.Results;

namespace SharedKernel.Convergence;

/// <summary>Runs ordered steps in preview or apply mode.</summary>
public sealed class ConvergenceRun
{
    private readonly IConvergenceStep[] steps;
    private readonly string[] names;
    private readonly int[][] requirements;

    /// <summary>Creates a run over the steps, in the order they are given. Each step's name is read once, here.</summary>
    /// <param name="steps">The steps. Their names must be non-blank and unique.</param>
    /// <exception cref="ArgumentNullException"><paramref name="steps"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A step is <see langword="null"/>, a name is blank, two steps share a name, or a step requires a name that is not an earlier step.</exception>
    public ConvergenceRun(IReadOnlyList<IConvergenceStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        this.steps = new IConvergenceStep[steps.Count];
        names = new string[steps.Count];
        requirements = new int[steps.Count][];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index] ?? throw new ArgumentException("A step may not be null.", nameof(steps));
            var name = step.Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("A step needs a non-blank name.", nameof(steps));
            }

            if (!seen.Add(name))
            {
                throw new ArgumentException($"Two steps are named '{name}'.", nameof(steps));
            }

            this.steps[index] = step;
            names[index] = name;
        }

        for (var index = 0; index < this.steps.Length; index++)
        {
            requirements[index] = ResolveRequirements(this.steps, names, index);
        }
    }

    /// <summary>Observes the steps in order and, when asked, applies what they plan.</summary>
    /// <remarks>
    /// A preview never calls an apply action. An apply observes a step, applies its changes in order and observes it again. A step ends
    /// satisfied only when it was satisfied, or every change was applied and the second observation is satisfied. A step that does not
    /// end satisfied (a failed, unsupported or unauthorized change, a blocked step, or one still unsatisfied after its changes) is not
    /// retried; every later step that needs it, directly or through another step, is reported blocked without being observed, and steps
    /// that do not need it still run. A preview treats pending changes as not holding back later steps; only a blocked step does.
    /// </remarks>
    /// <param name="apply">Applies the planned changes.</param>
    /// <param name="authorizeElevation">Approves elevation for a step name and change; without it every elevated change is denied.</param>
    /// <param name="cancellationToken">Cancels the run before the next observation or change.</param>
    /// <returns>What the run saw and did.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="InvalidOperationException">A step returned no task or no observation.</exception>
    /// <remarks>
    /// Exceptions thrown by a step's <see cref="IConvergenceStep.Observe"/> or by <paramref name="authorizeElevation"/> are not caught: they
    /// are bugs in the caller's code, not failed changes, and propagate from this method.
    /// </remarks>
    public async Task<ConvergenceReport> Run(
        bool apply = false, Func<string, PlannedChange, bool>? authorizeElevation = null, CancellationToken cancellationToken = default)
    {
        List<StepReport> reports = [];
        var planned = 0;
        var blocked = false;
        var unsatisfied = false;
        var met = new bool[steps.Length];
        for (var index = 0; index < steps.Length; index++)
        {
            var step = steps[index];
            var name = names[index];
            cancellationToken.ThrowIfCancellationRequested();
            var unmet = requirements[index].Where(required => !met[required]).Select(required => (int?)required).FirstOrDefault();
            if (unmet is { } missing)
            {
                var reason = $"Requires '{names[missing]}', which did not end satisfied.";
                reports.Add(new StepReport(name, StepObservation.Blocked(reason), [], null));
                blocked = true;
                unsatisfied = true;
                continue;
            }

            var observed = await Observe(step, name, cancellationToken).ConfigureAwait(false);
            planned += observed.PlannedChanges.Count;
            if (observed.Kind == ObservationKind.Blocked)
            {
                reports.Add(new StepReport(name, observed, [], null));
                blocked = true;
                unsatisfied = true;
                continue;
            }

            if (!apply)
            {
                // WHY: a preview cannot know what applying would do, so pending changes do not hold back the steps that follow.
                reports.Add(new StepReport(name, observed, [], null));
                met[index] = true;
                unsatisfied |= observed.Kind != ObservationKind.Satisfied;
                continue;
            }

            if (observed.Kind == ObservationKind.Satisfied)
            {
                reports.Add(new StepReport(name, observed, [], null));
                met[index] = true;
                continue;
            }

            var executions = await Execute(name, observed, step.ChangesAreIndependent, authorizeElevation, cancellationToken).ConfigureAwait(false);
            var allApplied = executions.Count == observed.PlannedChanges.Count && executions.All(static execution => execution.Outcome == ChangeOutcome.Applied);
            if (!allApplied && !step.ChangesAreIndependent)
            {
                reports.Add(new StepReport(name, observed, executions, null));
                unsatisfied = true;
                continue;
            }

            var remaining = await Observe(step, name, cancellationToken).ConfigureAwait(false);
            reports.Add(new StepReport(name, observed, executions, remaining));
            if (allApplied && remaining.Kind == ObservationKind.Satisfied)
            {
                met[index] = true;
                continue;
            }

            blocked |= remaining.Kind == ObservationKind.Blocked;
            unsatisfied = true;
        }

        var complete = !unsatisfied && (apply || planned == 0);
        return new ConvergenceReport(apply, reports.AsReadOnly(), planned, blocked, complete);
    }

    private static int[] ResolveRequirements(IConvergenceStep[] steps, string[] names, int index)
    {
        var declared = steps[index].Requires;
        if (declared is null)
        {
            return index == 0 ? [] : [index - 1];
        }

        var resolved = new List<int>(declared.Count);
        foreach (var required in declared)
        {
            var position = string.IsNullOrWhiteSpace(required) ? -1 : Array.IndexOf(names, required);
            if (position < 0 || position >= index)
            {
                throw new ArgumentException($"Step '{names[index]}' requires '{required}', which is not an earlier step.", nameof(steps));
            }

            resolved.Add(position);
        }

        return [.. resolved];
    }

    private static async Task<IReadOnlyList<ChangeExecution>> Execute(
        string stepName, StepObservation observed, bool independent, Func<string, PlannedChange, bool>? authorizeElevation, CancellationToken cancellationToken)
    {
        List<ChangeExecution> executions = [];
        foreach (var change in observed.PlannedChanges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var execution = await ExecuteOne(stepName, change, authorizeElevation, cancellationToken).ConfigureAwait(false);
            executions.Add(execution);
            if (execution.Outcome != ChangeOutcome.Applied && !independent)
            {
                break;
            }
        }

        return executions.AsReadOnly();
    }

    private static async Task<StepObservation> Observe(IConvergenceStep step, string name, CancellationToken cancellationToken)
    {
        var task = step.Observe(cancellationToken) ?? throw new InvalidOperationException($"Step '{name}' returned no task.");
        return await task.ConfigureAwait(false) ?? throw new InvalidOperationException($"Step '{name}' returned no observation.");
    }

    [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "A change action is caller code; any exception it throws is recorded as that change's failure so the report keeps what was already applied. Only cancellation of the run token propagates.")]
    private static async Task<ChangeExecution> ExecuteOne(
        string stepName, PlannedChange change, Func<string, PlannedChange, bool>? authorizeElevation, CancellationToken cancellationToken)
    {
        if (change.Privilege == ChangePrivilege.Unsupported)
        {
            return new ChangeExecution(stepName, change.Description, change.Privilege, ChangeOutcome.Unsupported, "The step cannot perform this change.");
        }

        if (change.Privilege == ChangePrivilege.Elevated && authorizeElevation?.Invoke(stepName, change) != true)
        {
            return new ChangeExecution(stepName, change.Description, change.Privilege, ChangeOutcome.ElevationDenied, "Elevation was not authorized for this change.");
        }

        try
        {
            var result = await change.Apply(cancellationToken).ConfigureAwait(false);
            return result.IsSuccess
                ? new ChangeExecution(stepName, change.Description, change.Privilege, ChangeOutcome.Applied, null)
                : new ChangeExecution(stepName, change.Description, change.Privilege, ChangeOutcome.Failed, Describe(result));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new ChangeExecution(
                stepName, change.Description, change.Privilege, ChangeOutcome.Failed, $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private static string Describe(Result result)
    {
        if (result.ErrorDetails is not { } error)
        {
            return "The change failed without reporting an error.";
        }

        if (error.ValidationErrors is not { Count: > 0 } validation)
        {
            return error.ToString();
        }

        var messages = validation.Select(static pair => $"{pair.Key}: {string.Join(", ", pair.Value)}");
        return $"{error} ({string.Join("; ", messages)})";
    }
}
