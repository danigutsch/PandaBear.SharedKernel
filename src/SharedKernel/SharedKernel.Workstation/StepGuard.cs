using System.ComponentModel;
using System.Security;
using SharedKernel.Convergence;
using SharedKernel.Results;

namespace SharedKernel.Workstation;

/// <summary>Turns the failures of a host into blocked observations and failed changes. A cancellation always propagates.</summary>
internal static class StepGuard
{
    /// <summary>Observes a step. A state that cannot be read, or that no change may touch, blocks the step.</summary>
    public static async Task<StepObservation> Observe(Func<Task<StepObservation>> observe)
    {
        try
        {
            return await observe().ConfigureAwait(false);
        }
        catch (Exception exception) when (IsHostFailure(exception))
        {
            return StepObservation.Blocked(exception.Message);
        }
    }

    /// <summary>Creates a change that fails with the message of a host failure.</summary>
    public static PlannedChange Change(string description, ChangePrivilege privilege, Func<CancellationToken, Task> apply) => new(
        description,
        privilege,
        async cancellationToken =>
        {
            try
            {
                await apply(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (Exception exception) when (IsHostFailure(exception))
            {
                return Result.Error(exception.Message);
            }
        });

    /// <summary>Returns the observation of the given changes, or a satisfied one without changes.</summary>
    public static StepObservation Planned(IReadOnlyList<PlannedChange> changes) =>
        changes.Count == 0 ? StepObservation.Satisfied() : StepObservation.Changes(changes);

    /// <summary>Reports whether an exception describes the host, not a bug or a cancellation.</summary>
    public static bool IsHostFailure(Exception exception) => exception is InvalidOperationException
        or IOException
        or UnauthorizedAccessException
        or TimeoutException
        or SecurityException
        or PlatformNotSupportedException
        or Win32Exception;
}
