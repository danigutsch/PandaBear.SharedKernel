namespace SharedKernel.Packages;

/// <summary>Something in one phase that could not be determined or that no step may change.</summary>
public sealed class PackageSetupProblem
{
    /// <summary>Creates a problem.</summary>
    internal PackageSetupProblem(PackageSetupPhase phase, string message)
    {
        Phase = phase;
        Message = message;
    }

    /// <summary>Gets the phase.</summary>
    public PackageSetupPhase Phase { get; }

    /// <summary>Gets the reason. It can include a program's own output, so escape it before printing.</summary>
    public string Message { get; }
}
