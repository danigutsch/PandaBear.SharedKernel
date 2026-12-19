using SharedKernel.Results;

namespace SharedKernel.Convergence;

/// <summary>One change a step plans, with the privilege it needs and the action that performs it.</summary>
public sealed class PlannedChange
{
    /// <summary>Creates a planned change.</summary>
    /// <param name="description">What the change does. It appears in reports and logs, so it must not contain a secret.</param>
    /// <param name="privilege">How the change must be executed.</param>
    /// <param name="apply">Performs the change. It rechecks current state and treats an already satisfied change as success.</param>
    /// <exception cref="ArgumentException"><paramref name="description"/> is null or blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="apply"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="privilege"/> is not a defined <see cref="ChangePrivilege"/> value.</exception>
    public PlannedChange(string description, ChangePrivilege privilege, Func<CancellationToken, Task<Result>> apply)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(apply);
        if (!Enum.IsDefined(privilege))
        {
            throw new ArgumentOutOfRangeException(nameof(privilege), privilege, "The privilege is not a defined value.");
        }

        Description = description;
        Privilege = privilege;
        Apply = apply;
    }

    /// <summary>Gets what the change does.</summary>
    public string Description { get; }

    /// <summary>Gets how the change must be executed.</summary>
    public ChangePrivilege Privilege { get; }

    /// <summary>Gets the action that performs the change.</summary>
    internal Func<CancellationToken, Task<Result>> Apply { get; }
}
