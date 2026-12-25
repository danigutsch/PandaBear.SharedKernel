namespace SharedKernel.Packages;

/// <summary>What one phase of the setup needs, and what it could not determine.</summary>
/// <param name="Steps">The pending steps, in the order in which they must run.</param>
/// <param name="Problems">What could not be determined or must be resolved by the user.</param>
internal sealed record SetupObservation(IReadOnlyList<SetupStep> Steps, IReadOnlyList<string> Problems)
{
    /// <summary>Gets the names of what is installed and not declared, which is information only.</summary>
    public IReadOnlyList<string> Undeclared { get; init; } = [];

    /// <summary>Gets the observation of a phase that needs nothing.</summary>
    public static SetupObservation Nothing { get; } = new([], []);

    /// <summary>Returns the observation of a phase that could not be read at all.</summary>
    public static SetupObservation Unknown(string problem) => new([], [problem]);
}
