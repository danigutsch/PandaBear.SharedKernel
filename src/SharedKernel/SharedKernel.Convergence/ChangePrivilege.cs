namespace SharedKernel.Convergence;

/// <summary>How a planned change must be executed, as the step that planned it decides.</summary>
public enum ChangePrivilege
{
    /// <summary>The change needs no elevation.</summary>
    Unprivileged,

    /// <summary>The change needs elevation, which the caller must authorize for that step and change.</summary>
    Elevated,

    /// <summary>The step cannot safely perform the change.</summary>
    Unsupported,
}
