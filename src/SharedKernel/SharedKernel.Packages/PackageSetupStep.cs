namespace SharedKernel.Packages;

/// <summary>One change that a host needs besides its packages.</summary>
public sealed class PackageSetupStep
{
    /// <summary>Creates a step.</summary>
    internal PackageSetupStep(PackageSetupPhase phase, string description, PackageChangePrivilege privilege)
    {
        Phase = phase;
        Description = description;
        Privilege = privilege;
    }

    /// <summary>Gets the phase that the step belongs to.</summary>
    public PackageSetupPhase Phase { get; }

    /// <summary>Gets what the step does, such as <c>connect tool:hardware-observe</c>.</summary>
    public string Description { get; }

    /// <summary>Gets the privilege that the step needs.</summary>
    public PackageChangePrivilege Privilege { get; }
}
