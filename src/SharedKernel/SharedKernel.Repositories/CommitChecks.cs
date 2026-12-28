namespace SharedKernel.Repositories;

/// <summary>The checks of one commit.</summary>
/// <param name="State">What they say together.</param>
/// <param name="Total">How many checks the forge reports for the commit.</param>
/// <param name="NotPassed">The names of the checks that failed or have not finished.</param>
public sealed record CommitChecks(CommitCheckState State, int Total, IReadOnlyList<string> NotPassed);
